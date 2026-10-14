namespace backend.Tests.Pricing;

public class MoneyAllocatorTests
{
    [Fact]
    public void Single_share_gets_full_amount()
    {
        var result = MoneyAllocator.Allocate(55_000m, [(1, 300m)], "VND");

        Assert.Equal(55_000m, result[1]);
    }

    [Fact]
    public void Shares_are_proportional_to_weight()
    {
        var result = MoneyAllocator.Allocate(60_000m, [(1, 100m), (2, 200m)], "VND");

        Assert.Equal(20_000m, result[1]);
        Assert.Equal(40_000m, result[2]);
    }

    [Fact]
    public void Vnd_rounding_reconciles_to_total()
    {
        // 100 000 / 3 is not a whole number of VND
        var result = MoneyAllocator.Allocate(100_000m, [(1, 1m), (2, 1m), (3, 1m)], "VND");

        Assert.Equal(100_000m, result.Values.Sum());
        Assert.All(result.Values, x => Assert.Equal(decimal.Truncate(x), x));
        // The leftover unit goes to the first key on a tie (deterministic)
        Assert.Equal(33_334m, result[1]);
        Assert.Equal(33_333m, result[2]);
        Assert.Equal(33_333m, result[3]);
    }

    [Fact]
    public void Usd_rounding_uses_cents()
    {
        var result = MoneyAllocator.Allocate(10.00m, [(1, 1m), (2, 1m), (3, 1m)], "USD");

        Assert.Equal(10.00m, result.Values.Sum());
        Assert.Equal(3.34m, result[1]);
        Assert.Equal(3.33m, result[2]);
    }

    [Fact]
    public void Largest_remainder_gets_the_leftover_unit()
    {
        // exact shares: 1.4 / 3.6 -> floors 1 / 3, leftover 1 unit -> goes to the 0.6 remainder
        var result = MoneyAllocator.Allocate(5m, [(1, 7m), (2, 18m)], "VND");

        Assert.Equal(1m, result[1]);
        Assert.Equal(4m, result[2]);
    }

    [Fact]
    public void All_zero_weights_split_evenly()
    {
        var result = MoneyAllocator.Allocate(30_000m, [(1, 0m), (2, 0m)], "VND");

        Assert.Equal(15_000m, result[1]);
        Assert.Equal(15_000m, result[2]);
    }

    [Fact]
    public void Zero_amount_gives_zero_shares()
    {
        var result = MoneyAllocator.Allocate(0m, [(1, 5m), (2, 5m)], "VND");

        Assert.All(result.Values, x => Assert.Equal(0m, x));
    }

    [Fact]
    public void Duplicate_keys_are_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            MoneyAllocator.Allocate(10m, [(1, 1m), (1, 2m)], "VND"));
    }

    [Theory]
    [InlineData("VND", 0)]
    [InlineData("vnd", 0)]
    [InlineData("JPY", 0)]
    [InlineData("USD", 2)]
    [InlineData("KWD", 3)]
    [InlineData("", 2)]
    public void Currency_precision_follows_iso_4217(string currency, int decimals)
    {
        Assert.Equal(decimals, CurrencyPrecision.GetDecimals(currency));
    }
}
