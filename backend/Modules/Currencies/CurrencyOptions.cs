// Section "Store": tiền tệ niêm yết giá sản phẩm, cũng là tiền tệ của order.
// Giá ProductVariant chưa có tiền tệ riêng nên mọi order dùng BaseCurrency.
public class StoreCurrencyOptions
{
    public const string SectionName = "Store";

    public string BaseCurrency { get; set; } = "VND";
}

// Section "ExchangeRates": tỷ giá cũ hơn MaxAgeHours bị coi là không hợp lệ (fail closed).
public class ExchangeRateOptions
{
    public const string SectionName = "ExchangeRates";

    public int MaxAgeHours { get; set; } = 48;
}

// Kết quả quy đổi, lưu kèm để audit (số gốc, tiền tệ gốc, tỷ giá, nguồn, thời điểm tỷ giá)
public sealed record CurrencyConversion(
    decimal OriginalAmount,
    string OriginalCurrency,
    decimal Amount,
    string Currency,
    decimal Rate,
    string Source,
    DateTime? RateEffectiveAt,
    int? ExchangeRateId);
