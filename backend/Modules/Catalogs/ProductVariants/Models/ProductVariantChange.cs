public class ProductVariantChange
{
    public ProductVariantChangeType Type { get; set; }

    public int ProductVariantId { get; set; }

    public int? ProductId { get; set; }

    public object? OldValue { get; set; }

    public object? NewValue { get; set; }

    public string? Message { get; set; }
}