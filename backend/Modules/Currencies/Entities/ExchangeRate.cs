using System.ComponentModel.DataAnnotations.Schema;

// Tỷ giá do admin nhập (append-only để còn audit): 1 FromCurrency = Rate ToCurrency.
// Chỉ dùng tỷ giá có EffectiveAt <= now và chưa quá hạn (ExchangeRateOptions.MaxAgeHours).
[Table("ExchangeRates")]
public class ExchangeRate : Entity
{
    public string FromCurrency { get; set; } = null!;
    public string ToCurrency { get; set; } = null!;
    public decimal Rate { get; set; }
    public string Source { get; set; } = null!;
    public DateTime EffectiveAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? CreatedByUserId { get; set; }
    public string? Note { get; set; }
}
