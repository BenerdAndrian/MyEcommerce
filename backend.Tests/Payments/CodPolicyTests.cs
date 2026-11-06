using es;
using Microsoft.Extensions.Options;

namespace backend.Tests.Payments;

public class CodPolicyTests
{
    private static CodAvailabilityPolicy Policy(string[] countries, string[] providers) =>
        new(Options.Create(new CodOptions { Countries = countries.ToList(), ShippingProviders = providers.ToList() }));

    private static readonly List<PaymentMethods> Methods =
    [
        new() { Id = 1, PaymentName = "COD", PaymentCode = "COD", PaymentMethodType = PaymentMethodType.Cod, isActive = true },
        new() { Id = 2, PaymentName = "VNPay", PaymentCode = "VNPAY", PaymentMethodType = PaymentMethodType.Online, isActive = true }
    ];

    [Fact]
    public void Cod_needs_a_supported_market_and_a_configured_provider()
    {
        Assert.True(Policy(["VN"], ["GHN"]).IsAvailable("vn"));
        Assert.False(Policy(["VN"], ["GHN"]).IsAvailable("TH"));
        Assert.False(Policy(["VN"], []).IsAvailable("VN"));
        Assert.False(Policy(["VN"], ["GHN"]).IsAvailable(null));
        Assert.True(Policy(["VN"], ["GHN"]).SupportsProvider("ghn"));
        Assert.False(Policy(["VN"], ["GHN"]).SupportsProvider("EasyPost"));
        Assert.False(Policy(["VN"], ["GHN"]).SupportsProvider(null));
    }

    [Fact]
    public void Default_configuration_keeps_cod_off_until_a_provider_is_configured()
    {
        var defaults = new CodAvailabilityPolicy(Options.Create(new CodOptions()));
        Assert.False(defaults.IsAvailable("VN"));
        Assert.False(defaults.SupportsProvider("GHN"));
    }

    [Fact]
    public void Default_payment_method_follows_cod_availability()
    {
        Assert.Equal(1, CheckoutPricing.GetDefaultPaymentMethodId(true, Methods));
        Assert.Equal(2, CheckoutPricing.GetDefaultPaymentMethodId(false, Methods));
    }

    [Fact]
    public void Eligibility_checks_market_then_every_parcel_provider_then_cap_then_refusals()
    {
        bool Ghn(string code) => code == "GHN";
        Assert.Null(CodEligibilityRules.Blocker(true, ["GHN"], Ghn, 4_000_000, 5_000_000, 1, 2));
        Assert.Equal(CodEligibilityRules.MarketMessage, CodEligibilityRules.Blocker(false, ["GHN"], Ghn, 1, 0, 0, 0));
        Assert.Equal(CodEligibilityRules.ProviderMessage, CodEligibilityRules.Blocker(true, ["GHN", "EasyPost"], Ghn, 1, 0, 0, 0));
        Assert.Equal(CodEligibilityRules.ProviderMessage, CodEligibilityRules.Blocker(true, [], Ghn, 1, 0, 0, 0));
        Assert.Contains("cần thanh toán trước", CodEligibilityRules.Blocker(true, ["GHN"], Ghn, 5_000_001, 5_000_000, 0, 2));
        Assert.Null(CodEligibilityRules.Blocker(true, ["GHN"], Ghn, 99_000_000, 0, 0, 2));        // 0 = không giới hạn
        Assert.Equal(CodEligibilityRules.RefusedMessage, CodEligibilityRules.Blocker(true, ["GHN"], Ghn, 1, 0, 2, 2));
        Assert.Null(CodEligibilityRules.Blocker(true, ["GHN"], Ghn, 1, 0, 5, 0));                 // 0 = không chặn
    }

    [Fact]
    public void Cod_amount_per_parcel_adds_up_to_each_line_even_when_a_line_is_split()
    {
        // Dòng 1: 3 cái, khách trả 100 000 (chia 2 kiện: 2 + 1); dòng 2: 1 cái, 50 001 ở kiện 2; dòng 3 không trong kiện nào
        var result = CodAmountRules.PerParcel(
            [(1, 3, 100_000m), (2, 1, 50_001m), (3, 2, 0m)],
            [(10, 1, 2), (20, 1, 1), (20, 2, 1)],
            "VND");
        Assert.Equal(66_667m, result[10]);
        Assert.Equal(33_333m + 50_001m, result[20]);
        Assert.Equal(150_001m, result.Values.Sum());
    }
}
