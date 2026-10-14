using backend.Tests.Fakes;
using ef;
using InteractHub.Api.Infrastructure.Redis;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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

    // extraProviders: adapter giả thêm cho provider khác (vd. "GHN") bên cạnh FakeShippingProvider ("EasyPost")
    public AppHarness(IDictionary<string, string?>? configuration = null, params IShippingProvider[] extraProviders)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });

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
        builder.Services.AddScoped(_ => _db.CreateContext(SaveFailure));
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
        builder.Services.RemoveAll<ICurrentUserService>();
        builder.Services.AddSingleton<ICurrentUserService>(CurrentUser);

        _app = builder.Build();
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

    public void ActAs(int userId, string role)
    {
        CurrentUser.Anonymous = false;
        CurrentUser.UserId = userId;
        CurrentUser.Role = role;
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _db.Dispose();
    }
}
