namespace backend.Tests.Pricing;

// "Giao nhanh" ở checkout chỉ hiện khi thật sự đến sớm hơn "Tiết kiệm"
public class ShippingOptionRulesTests
{
    [Theory]
    [InlineData(4, 2, true, true)]     // nhanh hơn 2 ngày → hiện
    [InlineData(2, 2, true, false)]    // hãng chỉ có một dịch vụ → cùng số ngày → ẩn
    [InlineData(2, 3, true, false)]    // chậm hơn → ẩn
    [InlineData(null, 2, true, false)] // không biết số ngày của "Tiết kiệm" → không khẳng định nhanh hơn
    [InlineData(4, null, true, false)]
    [InlineData(null, 2, false, true)] // không có "Tiết kiệm" → "Giao nhanh" là lựa chọn duy nhất
    public void Fastest_is_offered_only_when_it_arrives_sooner(int? economyDays, int? fastestDays, bool hasEconomy, bool offered) =>
        Assert.Equal(offered, ShippingOptionRules.OfferFastest(economyDays, fastestDays, hasEconomy));
}
