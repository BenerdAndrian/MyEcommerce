using backend.Tests.Fakes;
using ef;
using InteractHub.Api.Infrastructure.Redis;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace backend.Tests.Infrastructure;

// Toàn bộ DI thật của ứng dụng (AddApplicationServices) trên SQLite in-memory có seed HasData.
// Chỉ thay biên ngoài: Redis (bộ nhớ), nhà vận chuyển (FakeShippingProvider, không gọi mạng),
// API merchant VNPay/QueryDR (FakeVnPayApiHandler, mặc định 503), người dùng hiện tại (TestCurrentUser). Hosted worker không chạy (không Start host).
// Giá trị cấu hình VNPay ở đây là giá trị test, không phải secret thật.
public sealed class AppHarness : IAsyncDisposable
{
    public const string VnPayTestSecret = "harness-only-hash-secret-0123456789";

    private readonly SqliteTestDb _db = new();
    private readonly WebApplication _app;

    public InMemoryRedisService Redis { get; } = new();
    public FakeShippingProvider Carrier { get; } = new();
    public FakeVnPayApiHandler VnPayApi { get; } = new();
    public TestCurrentUser CurrentUser { get; } = new();
    public FailingSaveInterceptor SaveFailure { get; } = new();
    public TransactionHookInterceptor TransactionHook { get; } = new();
    public FakeCloudStorage Storage { get; } = new();
    public FakeDocumentStorage Documents { get; } = new();
    public RecordingPushChannel Pushes { get; } = new();
    public FakeTrackingSource Tracking { get; } = new();
    public RecordingEmailSender Emails { get; } = new();
    public ErrorLogCollector ServerErrors { get; } = new();

    // extraProviders: adapter giả thêm cho provider khác (vd. "GHN") bên cạnh FakeShippingProvider ("EasyPost")
    public AppHarness(IDictionary<string, string?>? configuration = null, params IShippingProvider[] extraProviders)
        : this(configuration, http: false, extraProviders)
    {
    }

    // Thêm / thay service sau khi DI thật đã đăng ký (vd. adapter giả mang mã nhà cung cấp thật)
    public static AppHarness WithServices(IDictionary<string, string?>? configuration, Action<IServiceCollection> services) =>
        new(configuration, http: false, [], services);

    // Chế độ HTTP (s15n): thêm pipeline thật (controller + RequestValidationFilter + ExceptionMiddleware + phân quyền) trên
    // Kestrel 127.0.0.1 cổng ngẫu nhiên, không ra mạng ngoài. Người dùng của request = CurrentUser (ActAs) qua scheme test
    // HarnessAuthHandler; service đọc user từ claim như CurrentUserService thật. JWT thật kiểm ở test Auth riêng.
    public static async Task<AppHarness> StartHttpAsync(IDictionary<string, string?>? configuration = null)
    {
        var harness = new AppHarness(configuration, http: true, []);
        await harness._app.StartAsync();
        var address = harness._app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        harness.Http = new HttpClient { BaseAddress = new Uri(address) };
        return harness;
    }

    // Chỉ có ở chế độ HTTP
    public HttpClient Http { get; private set; } = null!;

    public IEnumerable<RouteEndpoint> ControllerEndpoints =>
        _app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(x => x.Metadata.GetMetadata<ControllerActionDescriptor>() != null);

    private readonly bool _http;

    private AppHarness(IDictionary<string, string?>? configuration, bool http, IShippingProvider[] extraProviders, Action<IServiceCollection>? extraServices = null)
    {
        _http = http;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        // Test không ghi log ra hệ điều hành (Windows Event Log có thể cần quyền riêng).
        // Giữ lỗi trong bộ nhớ cho cả chế độ service và HTTP.
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(ServerErrors);

        var settings = new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-key-test-key-test-key-test-key-1234",
            ["VnPay:TmnCode"] = "HARNESS1",
            ["VnPay:HashSecret"] = VnPayTestSecret,
            ["VnPay:ReturnUrl"] = "https://shop.invalid/payment-return"
        };
        foreach (var (key, value) in configuration ?? new Dictionary<string, string?>())
            settings[key] = value;
        builder.Configuration.AddInMemoryCollection(settings);

        builder.Services.AddSingleton<IConnectionMultiplexer>(_ => throw new InvalidOperationException("no redis in tests"));
        builder.Services.AddScoped(sp => _db.CreateContext(SaveFailure, TransactionHook, sp.GetRequiredService<DomainEventOutboxInterceptor>(), sp.GetRequiredService<AfterCommitInterceptor>(), sp.GetRequiredService<OrderAuditInterceptor>()));
        builder.Services.AddApplicationServices(builder.Configuration);

        builder.Services.RemoveAll<IRedisService>();
        builder.Services.AddSingleton<IRedisService>(Redis);
        builder.Services.RemoveAll<IShippingProvider>();
        builder.Services.AddSingleton<IShippingProvider>(Carrier);
        foreach (var provider in extraProviders)
            builder.Services.AddSingleton<IShippingProvider>(provider);
        builder.Services.AddHttpClient<IVnPayQueryClient, VnPayQueryClient>()
            .ConfigurePrimaryHttpMessageHandler(() => VnPayApi)
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
        builder.Services.AddSingleton(CurrentUser);
        extraServices?.Invoke(builder.Services);
        if (!http)
        {
            builder.Services.RemoveAll<ICurrentUserService>();
            builder.Services.AddSingleton<ICurrentUserService>(CurrentUser);
        }
        // Cloudinary giả (không gọi mạng); hành vi upload/xóa thật kiểm bằng CloudStorageServiceTests + live run
        builder.Services.RemoveAll<ICloudStorageService>();
        builder.Services.AddSingleton<ICloudStorageService>(Storage);
        builder.Services.RemoveAll<IPrivateDocumentStorage>();
        builder.Services.AddSingleton<IPrivateDocumentStorage>(Documents);
        // Ghi lại thông báo realtime đã đẩy (SignalR thật vẫn chạy, không có client)
        builder.Services.AddSingleton<INotificationPushChannel>(Pushes);
        // Đối soát tracking: nguồn giả cho provider của FakeShippingProvider (GHN thật vẫn đăng ký, không cấu hình → null)
        builder.Services.AddSingleton<ICarrierTrackingSource>(Tracking);
        // Email giả: ghi lại để test đọc link đặt lại mật khẩu / xác thực
        builder.Services.RemoveAll<IEmailSender>();
        builder.Services.AddSingleton<IEmailSender>(Emails);

        if (http)
        {
            builder.WebHost.UseSetting(WebHostDefaults.ServerUrlsKey, "http://127.0.0.1:0");
            builder.Services.AddApiControllers()
                .AddApplicationPart(typeof(ExceptionMiddleware).Assembly);
            builder.Services.AddAuthentication(HarnessAuthHandler.Scheme)
                .AddScheme<AuthenticationSchemeOptions, HarnessAuthHandler>(HarnessAuthHandler.Scheme, null);
            builder.Services.AddAuthorization();
            // Worker nền không chạy (giống chế độ thường): StartAsync sẽ khởi động chúng và tranh kết nối SQLite dùng chung
            builder.Services.RemoveAll<Microsoft.Extensions.Hosting.IHostedService>();
        }

        _app = builder.Build();

        if (http)
        {
            _app.UseMiddleware<ExceptionMiddleware>();
            _app.UseAuthentication();
            _app.UseAuthorization();
            _app.MapControllers();
        }
    }

    public StoreDbContext CreateDbContext() => _db.CreateContext();

    public AsyncServiceScope CreateScope() => _app.Services.CreateAsyncScope();

    public async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = CreateScope();
        return await action(scope.ServiceProvider);
    }

    public async Task RunAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = CreateScope();
        await action(scope.ServiceProvider);
    }

    public void ActAs(int userId, string role, params string[] moreRoles)
    {
        CurrentUser.Anonymous = false;
        CurrentUser.UserId = userId;
        CurrentUser.SetRoles([role, .. moreRoles]);
    }

    // Admin kiêm Warehouse được phân công rõ ràng (UserWarehouses) vào các kho cho trước: tài khoản vận hành
    // của test workflow. Admin đơn thuần không vận hành kho (D2).
    public async Task ActAsAdminOperatorAsync(int userId = 1, params int[] warehouseIds)
    {
        if (warehouseIds.Length == 0)
            warehouseIds = [1, 2];

        await using (var db = CreateDbContext())
        {
            foreach (var warehouseId in warehouseIds)
            {
                if (!await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(
                        db.Set<UserWarehouse>(), x => x.UserId == userId && x.WarehouseId == warehouseId))
                {
                    db.Set<UserWarehouse>().Add(new UserWarehouse { UserId = userId, WarehouseId = warehouseId, CreatedAt = DateTime.UtcNow });
                }
            }

            await db.SaveChangesAsync();
        }

        ActAs(userId, "Admin", "Warehouse");
    }

    public async ValueTask DisposeAsync()
    {
        if (_http)
        {
            Http?.Dispose();
            await _app.StopAsync();
        }

        await _app.DisposeAsync();
        _db.Dispose();
    }
}
