using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace backend.Tests.Pricing;

// Policy 13: tỷ giá tham khảo tự động qua provider giả (không gọi mạng)
public class ExchangeRateRefreshTests
{
    private sealed class FakeRates : IExchangeRateProvider
    {
        public Queue<Func<FetchedExchangeRate>> Responses { get; } = new();
        public int Calls { get; private set; }
        public string Source => "fake provider";

        public Task<FetchedExchangeRate> FetchAsync(string fromCurrency, string toCurrency, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Responses.Dequeue()());
        }
    }

    private static (AppHarness App, FakeRates Rates) Create()
    {
        var rates = new FakeRates();
        var app = new AppHarness(new Dictionary<string, string?>
        {
            ["ExchangeRates:Refresh:MaxAttempts"] = "2",
            ["ExchangeRates:Refresh:MaxChangePercent"] = "10"
        });
        return (app, rates);
    }

    private static Task<List<ExchangeRateRefreshResult>> RefreshAsync(AppHarness app, FakeRates rates) =>
        app.RunAsync(async sp =>
        {
            // Service thật, provider giả
            var service = ActivatorUtilities.CreateInstance<ExchangeRateRefreshService>(sp, rates);
            return await service.RefreshAsync(default);
        });

    [Fact]
    public async Task Valid_rate_is_stored_once_and_spikes_or_errors_never_overwrite_history()
    {
        var (app, rates) = Create();
        await using var _ = app;
        var now = DateTime.UtcNow;

        rates.Responses.Enqueue(() => new FetchedExchangeRate("USD", "VND", 25_000m, now.AddHours(-2)));
        Assert.Equal("added", (await RefreshAsync(app, rates)).Single().Outcome);

        // Cùng thời điểm cập nhật của nguồn: không ghi trùng
        rates.Responses.Enqueue(() => new FetchedExchangeRate("USD", "VND", 25_000m, now.AddHours(-2)));
        Assert.Equal("unchanged", (await RefreshAsync(app, rates)).Single().Outcome);

        // Lệch > 10%: bất thường → không ghi
        rates.Responses.Enqueue(() => new FetchedExchangeRate("USD", "VND", 30_000m, now.AddHours(-1)));
        Assert.Equal("rejected-spike", (await RefreshAsync(app, rates)).Single().Outcome);

        // Lỗi provider: thử lại MaxAttempts lần rồi bỏ, giữ tỷ giá cũ
        rates.Responses.Enqueue(() => throw new HttpRequestException("down"));
        rates.Responses.Enqueue(() => throw new HttpRequestException("down"));
        Assert.Equal("provider-error", (await RefreshAsync(app, rates)).Single().Outcome);

        // Dữ liệu cũ hơn MaxAgeHours / tương lai / <= 0: không ghi
        rates.Responses.Enqueue(() => new FetchedExchangeRate("USD", "VND", 25_100m, now.AddDays(-5)));
        Assert.Equal("stale", (await RefreshAsync(app, rates)).Single().Outcome);
        rates.Responses.Enqueue(() => new FetchedExchangeRate("USD", "VND", 0m, now));
        Assert.Equal("invalid-response", (await RefreshAsync(app, rates)).Single().Outcome);

        rates.Responses.Enqueue(() => new FetchedExchangeRate("USD", "VND", 25_200m, now.AddMinutes(-10)));
        Assert.Equal("added", (await RefreshAsync(app, rates)).Single().Outcome);

        await using var db = app.CreateDbContext();
        var history = await db.Set<ExchangeRate>().AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        Assert.Equal([25_000m, 25_200m], history.Select(x => x.Rate).ToArray());
        Assert.All(history, x => Assert.Equal("fake provider", x.Source));
    }

    [Fact]
    public async Task Converter_uses_the_refreshed_rate_with_its_source_for_the_audit_snapshot()
    {
        var (app, rates) = Create();
        await using var _ = app;

        rates.Responses.Enqueue(() => new FetchedExchangeRate("USD", "VND", 25_000m, DateTime.UtcNow.AddMinutes(-30)));
        await RefreshAsync(app, rates);

        var conversion = await app.RunAsync(sp => sp.GetRequiredService<ICurrencyConverter>().TryConvertAsync(7.25m, "USD", "VND"));

        Assert.NotNull(conversion);
        Assert.Equal(181_250m, conversion!.Amount);
        Assert.Equal("fake provider", conversion.Source);
    }
}
