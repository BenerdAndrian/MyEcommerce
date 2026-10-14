using backend.Tests.Fakes;
using Microsoft.Extensions.Options;

namespace backend.Tests.Pricing;

public class CurrencyConverterTests
{
    private static readonly DateTime Now = new(2026, 10, 13, 12, 0, 0, DateTimeKind.Utc);

    internal static CurrencyConverter Create(
        FakeExchangeRateRepository repository,
        DateTime? now = null,
        int maxAgeHours = 48)
    {
        return new CurrencyConverter(
            repository,
            new FixedTimeProvider(now ?? Now),
            Options.Create(new StoreCurrencyOptions { BaseCurrency = "VND" }),
            Options.Create(new ExchangeRateOptions { MaxAgeHours = maxAgeHours }));
    }

    internal static ExchangeRate UsdToVnd(decimal rate, DateTime effectiveAt, int id = 1)
    {
        return new ExchangeRate
        {
            Id = id,
            FromCurrency = "USD",
            ToCurrency = "VND",
            Rate = rate,
            Source = "Vietcombank sell rate",
            EffectiveAt = effectiveAt,
            CreatedAt = effectiveAt
        };
    }

    [Fact]
    public async Task Same_currency_is_identity_and_rounded()
    {
        var converter = Create(new FakeExchangeRateRepository());

        var result = await converter.TryConvertAsync(12_345.6m, "vnd", "VND");

        Assert.NotNull(result);
        Assert.Equal(12_346m, result!.Amount);
        Assert.Equal(1m, result.Rate);
        Assert.Equal("identity", result.Source);
    }

    [Fact]
    public async Task Converts_with_latest_effective_rate_and_keeps_audit_data()
    {
        var repository = new FakeExchangeRateRepository();
        repository.Items.Add(UsdToVnd(25_000m, Now.AddHours(-30), id: 1));
        repository.Items.Add(UsdToVnd(25_400m, Now.AddHours(-2), id: 2));
        // Not effective yet
        repository.Items.Add(UsdToVnd(30_000m, Now.AddHours(1), id: 3));

        var result = await Create(repository).TryConvertAsync(7.33m, "USD", "VND");

        Assert.NotNull(result);
        // 7.33 * 25 400 = 186 182 (whole VND)
        Assert.Equal(186_182m, result!.Amount);
        Assert.Equal("VND", result.Currency);
        Assert.Equal(7.33m, result.OriginalAmount);
        Assert.Equal("USD", result.OriginalCurrency);
        Assert.Equal(25_400m, result.Rate);
        Assert.Equal(2, result.ExchangeRateId);
        Assert.Equal("Vietcombank sell rate", result.Source);
    }

    [Fact]
    public async Task Missing_rate_fails_closed()
    {
        var result = await Create(new FakeExchangeRateRepository()).TryConvertAsync(5m, "USD", "VND");

        Assert.Null(result);
    }

    [Fact]
    public async Task Stale_rate_fails_closed()
    {
        var repository = new FakeExchangeRateRepository();
        repository.Items.Add(UsdToVnd(25_000m, Now.AddHours(-49)));

        var result = await Create(repository, maxAgeHours: 48).TryConvertAsync(5m, "USD", "VND");

        Assert.Null(result);
    }

    [Fact]
    public async Task Invalid_currency_code_fails_closed()
    {
        var result = await Create(new FakeExchangeRateRepository()).TryConvertAsync(5m, "", "VND");

        Assert.Null(result);
    }

    [Fact]
    public async Task Rate_is_read_once_per_scope()
    {
        var repository = new FakeExchangeRateRepository();
        repository.Items.Add(UsdToVnd(25_000m, Now.AddHours(-1)));
        var converter = Create(repository);

        await converter.TryConvertAsync(1m, "USD", "VND");
        await converter.TryConvertAsync(2m, "USD", "VND");

        Assert.Equal(1, repository.Lookups);
    }
}
