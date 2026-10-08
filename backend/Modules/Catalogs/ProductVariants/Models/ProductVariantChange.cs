public class ProductVariantChange
{
    public ProductVariantChangeType Type { get; set; }

    public int ProductVariantId { get; set; }

    public int? ProductId { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}