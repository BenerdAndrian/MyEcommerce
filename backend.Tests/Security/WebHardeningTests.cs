using System.Net;
using System.Reflection;
using backend.Tests.Infrastructure;
using ef;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace backend.Tests.Security;

// F (production audit s12): pipeline thật (Kestrel trên 127.0.0.1, cổng ngẫu nhiên, không ra mạng ngoài) với
// đúng các extension Program.cs dùng: CORS theo cấu hình, health live/ready, rate limit 429.
public class WebHardeningTests
{
    private sealed class Server : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required HttpClient Client { get; init; }
        public SqliteTestDb? Db { get; init; }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
            Db?.Dispose();
        }
    }

    private static async Task<Server> StartAsync(Dictionary<string, string?> settings, bool brokenDatabase = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Logging.ClearProviders().AddConsole();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.WebHost.UseSetting(Microsoft.AspNetCore.Hosting.WebHostDefaults.ServerUrlsKey, "http://127.0.0.1:0");

        SqliteTestDb? db = null;
        if (brokenDatabase)
        {
            builder.Services.AddDbContext<StoreDbContext>(o =>
                o.UseSqlServer("Server=127.0.0.1,1;Database=x;User Id=x;Password=x;Connect Timeout=1;TrustServerCertificate=True"));
        }
        else
        {
            db = new SqliteTestDb();
            builder.Services.AddScoped(_ => db.CreateContext());
        }

        builder.Services.AddWebHardening(builder.Configuration);

        var app = builder.Build();
        app.UseCors(CorsSettings.PolicyName);
        app.UseRateLimiter();
        app.MapHealthEndpoints();
        app.MapPost("/probe/auth", () => Results.Ok()).RequireRateLimiting(RateLimitPolicies.Auth);
        app.MapGet("/probe/open", () => Results.Ok());

        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

        return new Server { App = app, Client = new HttpClient { BaseAddress = new Uri(address) }, Db = db };
    }

    [Fact]
    public async Task Health_live_is_dependency_free_and_ready_reports_database_and_redis_without_details()
    {
        await using var server = await StartAsync([]);

        var live = await server.Client.GetAsync(WebHardening.LivePath);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Contains("\"Healthy\"", await live.Content.ReadAsStringAsync());

        // DB ổn, Redis không có → Degraded (vẫn 200, không gỡ instance khỏi load balancer)
        var ready = await server.Client.GetAsync(WebHardening.ReadyPath);
        var body = await ready.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Contains("\"database\":\"Healthy\"", body);
        Assert.Contains("\"redis\":\"Degraded\"", body);
        Assert.DoesNotContain("Exception", body);
    }

    [Fact]
    public async Task Health_ready_is_503_when_the_database_is_unreachable()
    {
        await using var server = await StartAsync([], brokenDatabase: true);

        var ready = await server.Client.GetAsync(WebHardening.ReadyPath);
        var body = await ready.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Contains("\"database\":\"Unhealthy\"", body);
        Assert.DoesNotContain("127.0.0.1", body);
        Assert.Equal(HttpStatusCode.OK, (await server.Client.GetAsync(WebHardening.LivePath)).StatusCode);
    }

    [Fact]
    public async Task Cors_allows_only_configured_origins()
    {
        await using var server = await StartAsync(new() { ["Cors:AllowedOrigins:0"] = "https://shop.example/" });

        async Task<HttpResponseMessage> Preflight(string origin)
        {
            var request = new HttpRequestMessage(HttpMethod.Options, "/probe/open");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "GET");
            return await server.Client.SendAsync(request);
        }

        var allowed = await Preflight("https://shop.example");
        Assert.Equal("https://shop.example", allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());

        var other = await Preflight("https://evil.example");
        Assert.False(other.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task No_configured_origin_means_no_cross_origin_access_and_wildcard_is_rejected()
    {
        await using (var server = await StartAsync([]))
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/probe/open");
            request.Headers.Add("Origin", "https://shop.example");
            Assert.False((await server.Client.SendAsync(request)).Headers.Contains("Access-Control-Allow-Origin"));
        }

        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Cors:AllowedOrigins:0"] = "*" }).Build();
        Assert.Throws<InvalidOperationException>(() => services.AddWebHardening(configuration));
    }

    [Fact]
    public async Task Auth_policy_returns_429_with_retry_after_once_the_window_is_used_up()
    {
        await using var server = await StartAsync(new() { ["RateLimiting:AuthPerMinute"] = "3" });

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await server.Client.PostAsync("/probe/auth", null)).StatusCode);

        var limited = await server.Client.PostAsync("/probe/auth", null);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
        Assert.Contains("\"statusCode\":429", await limited.Content.ReadAsStringAsync());

        // Endpoint không gắn policy không bị ảnh hưởng
        Assert.Equal(HttpStatusCode.OK, (await server.Client.GetAsync("/probe/open")).StatusCode);
    }

    [Fact]
    public async Task Rate_limiting_can_be_switched_off()
    {
        await using var server = await StartAsync(new() { ["RateLimiting:Enabled"] = "false", ["RateLimiting:AuthPerMinute"] = "1" });

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await server.Client.PostAsync("/probe/auth", null)).StatusCode);
    }

    [Fact]
    public void Policies_are_attached_to_login_payment_links_and_refund_actions_but_not_to_webhooks()
    {
        static string? Policy(Type controller, string action) =>
            controller.GetMethod(action)!.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName;

        Assert.Equal(RateLimitPolicies.Auth, Policy(typeof(AuthController), nameof(AuthController.Login)));
        Assert.Equal(RateLimitPolicies.Auth, Policy(typeof(AuthController), nameof(AuthController.Register)));
        Assert.Equal(RateLimitPolicies.PaymentLink, Policy(typeof(VnPayController), nameof(VnPayController.CreatePaymentUrlAsync)));
        Assert.Equal(RateLimitPolicies.PaymentLink, Policy(typeof(InteractHub.Api.Controllers.AfterSalesController), nameof(InteractHub.Api.Controllers.AfterSalesController.CreatePaymentUrl)));
        Assert.Equal(RateLimitPolicies.ProviderAction, Policy(typeof(PaymentRefundController), nameof(PaymentRefundController.Submit)));
        Assert.Equal(RateLimitPolicies.ProviderAction, Policy(typeof(PaymentRefundController), nameof(PaymentRefundController.Reconcile)));

        // Cổng thanh toán / carrier tự gửi lại: không bị giới hạn (mất callback = mất trạng thái)
        var webhookControllers = typeof(VnPayController).Assembly.GetTypes()
            .Where(x => x.Name is "GhnWebhookController" or "EasyPostWebhookController" or "LalamoveWebhookController" || x == typeof(VnPayController));
        foreach (var controller in webhookControllers)
        {
            Assert.Null(controller.GetCustomAttribute<EnableRateLimitingAttribute>());
            foreach (var method in controller.GetMethods().Where(m => m.Name.Contains("Ipn") || m.Name.Contains("Webhook") || m.Name.Contains("Return")))
                Assert.Null(method.GetCustomAttribute<EnableRateLimitingAttribute>());
        }
    }
}
