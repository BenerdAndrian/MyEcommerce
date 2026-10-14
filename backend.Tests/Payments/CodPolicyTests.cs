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
    public void Cod_needs_both_a_supported_market_and_a_supported_provider()
    {
        Assert.True(Policy(["VN"], ["EasyPost"]).IsAvailable("vn"));
        Assert.False(Policy(["VN"], ["EasyPost"]).IsAvailable("TH"));
        Assert.False(Policy(["VN"], []).IsAvailable("VN"));
        Assert.False(Policy(["VN"], ["EasyPost"]).IsAvailable(null));
        Assert.False(Policy(["VN"], ["GHN"]).IsAvailable("VN"));
    }

    [Fact]
    public void Default_configuration_keeps_cod_off_until_a_provider_is_configured()
    {
        var defaults = new CodAvailabilityPolicy(Options.Create(new CodOptions()));

        Assert.False(defaults.IsAvailable("VN"));
        Assert.Throws<BadRequestException>(() => defaults.EnsureAllowed(Methods[0], "VN"));
        defaults.EnsureAllowed(Methods[1], "VN");
    }

    [Fact]
    public void Default_payment_method_follows_cod_availability()
    {
        Assert.Equal(1, CheckoutPricing.GetDefaultPaymentMethodId(true, Methods));
        Assert.Equal(2, CheckoutPricing.GetDefaultPaymentMethodId(false, Methods));
    }
}
