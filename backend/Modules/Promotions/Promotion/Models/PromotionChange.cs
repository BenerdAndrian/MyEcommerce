public class PromotionChange
{
    public PromotionChangeType Type { get; set; }

    public int PromotionId { get; set; }

    public int? ProductId { get; set; }

    public int? ProductVariantId { get; set; }

    public int? CategoryId { get; set; }

    public int? TagId { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}