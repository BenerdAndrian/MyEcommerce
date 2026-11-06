using backend.Tests.Infrastructure;
using InteractHub.Api.Infrastructure.Redis;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace backend.Tests.Promotions;

public class PromotionEngineCheckoutTests
{
    // Session 6 (chạy app thật): checkout giỏ không áp voucher/coupon truyền newImplementation = null
    // (implementations.LastOrDefault()) → NullReferenceException → POST api/Checkout/myCart 500.
    [Fact]
    public async Task Apply_user_promotion_without_a_new_voucher_or_coupon_evaluates_normally()
    {
        using var db = new SqliteTestDb();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Logging.ClearProviders().AddConsole();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-key-test-key-test-key-test-key-1234"
        });
        builder.Services.AddSingleton<IConnectionMultiplexer>(_ => throw new InvalidOperationException("no redis in tests"));
        builder.Services.AddSingleton<IRedisService, RedisService>();
        builder.Services.AddScoped(_ => db.CreateContext());
        builder.Services.AddApplicationServices(builder.Configuration);

        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IPromotionEngine>();

        var result = await engine.ApplyUserPromotionAsync(
            [new OrderItemDto { ProductVariantId = 1, Quantity = 2 }],
            [],
            [],
            null,
            userId: 3);

        Assert.NotNull(result.Evaluation);
        Assert.Empty(result.ActiveUserPromotions);
        Assert.Empty(result.RemovedPromotions);
    }
}
