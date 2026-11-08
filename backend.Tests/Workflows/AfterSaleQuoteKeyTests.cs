namespace backend.Tests.Workflows;

// Khóa dịch vụ đã báo phí đổi hàng: theo mã dịch vụ ổn định, không theo tên hiển thị hay RateId từng lần lấy giá
public class AfterSaleQuoteKeyTests
{
    private static ShippingRateResultClassified Rate(string rateId, string service, string? code, string provider = "GHN", string carrier = "GHN") =>
        new() { RateId = rateId, ProviderCode = provider, Carrier = carrier, Service = service, ServiceCode = code };

    [Fact]
    public void Ghn_quote_key_uses_the_service_code_so_renaming_the_service_keeps_quotes_valid()
    {
        Assert.Equal("GHN|GHN|STANDARD", AfterSaleChargeRules.QuoteKey(Rate("GHN:standard", "Hàng nhẹ", "standard")));
        Assert.Equal(
            AfterSaleChargeRules.QuoteKey(Rate("GHN:standard", "Hàng nhẹ", "standard")),
            AfterSaleChargeRules.QuoteKey(Rate("GHN:standard", "Gói tiêu chuẩn", "standard")));
        Assert.NotEqual(
            AfterSaleChargeRules.QuoteKey(Rate("GHN:standard", "Hàng nhẹ", "standard")),
            AfterSaleChargeRules.QuoteKey(Rate("GHN:heavy", "Hàng nặng", "heavy")));
    }

    [Fact]
    public void EasyPost_quote_key_ignores_the_rate_id_that_changes_on_every_quote()
    {
        var first = Rate("rate_1", "Ground", null, "EasyPost", "USPS");
        var second = Rate("rate_2", "Ground", null, "EasyPost", "USPS");
        Assert.Equal("EASYPOST|USPS|GROUND", AfterSaleChargeRules.QuoteKey(first));
        Assert.Equal(AfterSaleChargeRules.QuoteKey(first), AfterSaleChargeRules.QuoteKey(second));
    }
}
