using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;
using ef;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

// F (production audit s12): CORS theo cấu hình, health check, giới hạn tần suất, header proxy, HSTS.
// Mọi giá trị là cấu hình vận hành (appsettings / env), không phải nghiệp vụ.

// Section "Cors": rỗng = không cho origin khác (chỉ same-origin). Không dùng AllowAnyOrigin.
public sealed class CorsSettings
{
    public const string SectionName = "Cors";
    public const string PolicyName = "configured-origins";

    public string[] AllowedOrigins { get; set; } = [];
}

// Section "RateLimiting": cửa sổ cố định 1 phút. Webhook carrier/IPN không bị giới hạn (cổng tự gửi lại).
public sealed class RateLimitSettings
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    // Đăng nhập / đăng ký theo IP (chống dò mật khẩu)
    public int AuthPerMinute { get; set; } = 10;

    // s15v DineIn 2d: API QR tại bàn (xem thực đơn + gửi yêu cầu gọi món) theo IP
    public int GuestOrderPerMinute { get; set; } = 30;
    public int ReservationPerMinute { get; set; } = 10;

    // Tạo link thanh toán theo user (mỗi lần tạo 1 giao dịch ở cổng)
    public int PaymentLinkPerMinute { get; set; } = 10;

    // Admin gửi/đối soát lệnh với provider (hoàn tiền) theo user
    public int ProviderActionPerMinute { get; set; } = 30;
}

// Section "ReverseProxy": IP proxy/load balancer tin cậy. Rỗng = không đọc X-Forwarded-* (giả mạo được);
// sau proxy phải khai báo, nếu không mọi client chung 1 IP (rate limit, vnp_IpAddr).
public sealed class ReverseProxySettings
{
    public const string SectionName = "ReverseProxy";

    public string[] KnownProxies { get; set; } = [];
}

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string PaymentLink = "payment-link";
    public const string ProviderAction = "provider-action";
    // s15v DineIn 2d: khách quét QR tại bàn (không đăng nhập) — theo IP
    public const string GuestOrder = "guest-order";
    public const string Reservations = "reservations";
}

public static class WebHardening
{
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";
    private const string ReadyTag = "ready";

    public static IServiceCollection AddWebHardening(this IServiceCollection services, IConfiguration configuration)
    {
        var cors = configuration.GetSection(CorsSettings.SectionName).Get<CorsSettings>() ?? new CorsSettings();
        var origins = cors.AllowedOrigins
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().TrimEnd('/'))
            .ToArray();

        if (origins.Contains("*"))
            throw new InvalidOperationException("Cors:AllowedOrigins không được chứa \"*\"; liệt kê từng origin.");

        services.AddCors(options => options.AddPolicy(CorsSettings.PolicyName, policy =>
        {
            if (origins.Length > 0)
            {
                policy.WithOrigins(origins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .WithExposedHeaders("Retry-After");
            }
        }));

        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", tags: [ReadyTag])
            // Redis là cache (rate packing, giỏ hàng tạm): mất Redis = suy giảm, không gỡ instance khỏi LB
            .AddCheck<RedisHealthCheck>("redis", failureStatus: HealthStatus.Degraded, tags: [ReadyTag]);

        var limits = configuration.GetSection(RateLimitSettings.SectionName).Get<RateLimitSettings>() ?? new RateLimitSettings();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();

                context.HttpContext.Response.ContentType = "application/json";
                await context.HttpContext.Response.WriteAsync(
                    JsonSerializer.Serialize(new
                    {
                        statusCode = StatusCodes.Status429TooManyRequests,
                        message = "Bạn thao tác quá nhanh, vui lòng thử lại sau."
                    }),
                    cancellationToken);
            };

            options.AddPolicy(RateLimitPolicies.Auth, context =>
                Partition($"ip:{ClientIp(context)}", limits.Enabled, limits.AuthPerMinute));

            options.AddPolicy(RateLimitPolicies.PaymentLink, context =>
                Partition(UserOrIp(context), limits.Enabled, limits.PaymentLinkPerMinute));

            options.AddPolicy(RateLimitPolicies.ProviderAction, context =>
                Partition(UserOrIp(context), limits.Enabled, limits.ProviderActionPerMinute));

            options.AddPolicy(RateLimitPolicies.GuestOrder, context =>
                Partition($"guest:{ClientIp(context)}", limits.Enabled, limits.GuestOrderPerMinute));
            options.AddPolicy(RateLimitPolicies.Reservations, context =>
                Partition(UserOrIp(context), limits.Enabled, limits.ReservationPerMinute));
        });

        var proxies = configuration.GetSection(ReverseProxySettings.SectionName).Get<ReverseProxySettings>() ?? new ReverseProxySettings();

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownProxies.Clear();

            foreach (var proxy in proxies.KnownProxies.Where(x => !string.IsNullOrWhiteSpace(x)))
                options.KnownProxies.Add(IPAddress.Parse(proxy.Trim()));
        });

        return services;
    }

    // Thứ tự: forwarded headers → (exception middleware của Program) → HSTS → CORS → auth → rate limit
    public static WebApplication UseForwardedHeadersIfConfigured(this WebApplication app)
    {
        var proxies = app.Configuration.GetSection(ReverseProxySettings.SectionName).Get<ReverseProxySettings>();

        if (proxies?.KnownProxies.Any(x => !string.IsNullOrWhiteSpace(x)) == true)
            app.UseForwardedHeaders();

        return app;
    }

    public static WebApplication UseHstsOutsideDevelopment(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
            app.UseHsts();

        return app;
    }

    public static WebApplication MapHealthEndpoints(this WebApplication app)
    {
        // Live: tiến trình còn chạy (không chạm phụ thuộc). Ready: DB (bắt buộc) + Redis (suy giảm).
        // Không trả chi tiết lỗi/exception ra ngoài.
        app.MapHealthChecks(LivePath, new HealthCheckOptions
        {
            Predicate = _ => false,
            ResponseWriter = WriteHealthAsync
        }).AllowAnonymous();

        app.MapHealthChecks(ReadyPath, new HealthCheckOptions
        {
            Predicate = x => x.Tags.Contains(ReadyTag),
            ResponseWriter = WriteHealthAsync
        }).AllowAnonymous();

        return app;
    }

    private static Task WriteHealthAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";

        return context.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.ToDictionary(x => x.Key, x => x.Value.Status.ToString())
        }));
    }

    private static RateLimitPartition<string> Partition(string key, bool enabled, int permitPerMinute) =>
        !enabled || permitPerMinute <= 0
            ? RateLimitPartition.GetNoLimiter(key)
            : RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });

    private static string ClientIp(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static string UserOrIp(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            ? $"user:{userId}"
            : $"ip:{ClientIp(context)}";
}

public sealed class DatabaseHealthCheck : IHealthCheck
{
    private readonly StoreDbContext _context;

    public DatabaseHealthCheck(StoreDbContext context)
    {
        _context = context;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : new HealthCheckResult(context.Registration.FailureStatus, "database unreachable");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "database unreachable");
        }
    }
}

public sealed class RedisHealthCheck : IHealthCheck
{
    private readonly IServiceProvider _services;

    public RedisHealthCheck(IServiceProvider services)
    {
        _services = services;
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var multiplexer = _services.GetService<IConnectionMultiplexer>();

            return Task.FromResult(multiplexer?.IsConnected == true
                ? HealthCheckResult.Healthy()
                : new HealthCheckResult(context.Registration.FailureStatus, "redis disconnected"));
        }
        catch (Exception)
        {
            return Task.FromResult(new HealthCheckResult(context.Registration.FailureStatus, "redis unavailable"));
        }
    }
}
