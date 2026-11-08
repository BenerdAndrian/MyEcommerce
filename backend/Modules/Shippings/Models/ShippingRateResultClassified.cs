public class ShippingRateResultClassified
{
    public string RateId{set;get;}=null!;
    // Provider tạo ra rate (ShippingRateService gắn): mua label/đối soát/hủy qua đúng provider này
    public string? ProviderCode{set;get;}
    public ShippingMethodType Method{set;get;} = ShippingMethodType.NotClassiFied;

    // Tên dịch vụ để hiển thị (có thể đổi chữ); không dùng làm khóa
    public string Service { get; set; } = null!;

    // Mã dịch vụ ổn định giữa các lần lấy giá của cùng provider (GHN: "standard" / "heavy"); null = Service đã ổn định
    // (EasyPost: tên dịch vụ của hãng). Khác RateId: RateId của EasyPost đổi mỗi lần lấy giá.
    public string? ServiceCode { get; set; }

    public string Carrier { get; set; } = string.Empty;

    // Sau ShippingRateService: đã quy đổi sang tiền tệ của order (Currency)
    public decimal Rate { get; set; }

    public string Currency { get; set; } = string.Empty;

    public int? DeliveryDays { get; set; }

    public bool DeliveryDateGuaranteed { get; set; }

    // Rate gốc của provider và tỷ giá đã dùng (audit)
    public decimal? OriginalRate { get; set; }

    public string? OriginalCurrency { get; set; }

    public decimal? ExchangeRate { get; set; }

    public string? ExchangeRateSource { get; set; }

    public DateTime? ExchangeRateEffectiveAt { get; set; }

    public int? ExchangeRateId { get; set; }

    // Bản sao gắn method mới; rate gốc (NotClassiFied) giữ nguyên trong danh sách
    public ShippingRateResultClassified CloneAs(ShippingMethodType method)
    {
        var clone = (ShippingRateResultClassified)MemberwiseClone();
        clone.Method = method;
        return clone;
    }

    public void ApplyConversion(CurrencyConversion conversion)
    {
        OriginalRate = conversion.OriginalAmount;
        OriginalCurrency = conversion.OriginalCurrency;
        ExchangeRate = conversion.Rate;
        ExchangeRateSource = conversion.Source;
        ExchangeRateEffectiveAt = conversion.RateEffectiveAt;
        ExchangeRateId = conversion.ExchangeRateId;
        Rate = conversion.Amount;
        Currency = conversion.Currency;
    }
}
