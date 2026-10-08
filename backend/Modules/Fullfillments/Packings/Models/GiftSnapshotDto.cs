public class GiftSnapshotDto
{
    public int ProductId { get; set; }

    public int ProductVariantId { get; set; }

    public string ProductName { get; set; } = null!;

    public string Sku { get; set; } = null!;

    public int Quantity { get; set; }

    public string? ImageUrl { get; set; }
}