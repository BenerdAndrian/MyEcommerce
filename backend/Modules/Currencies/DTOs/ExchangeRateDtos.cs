public class CreateExchangeRateDto
{
    public string FromCurrency { get; set; } = null!;
    public string ToCurrency { get; set; } = null!;
    public decimal Rate { get; set; }
    public string Source { get; set; } = null!;
    // Bỏ trống = hiệu lực ngay
    public DateTime? EffectiveAt { get; set; }
    public string? Note { get; set; }
}

public class ExchangeRateDto
{
    public int Id { get; set; }
    public string FromCurrency { get; set; } = null!;
    public string ToCurrency { get; set; } = null!;
    public decimal Rate { get; set; }
    public string Source { get; set; } = null!;
    public DateTime EffectiveAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? CreatedByUserId { get; set; }
    // Tên đăng nhập người nhập tỷ giá (null = không có / người dùng không còn → màn hình hiện #id)
    public string? CreatedByUserName { get; set; }
    public string? Note { get; set; }
}
