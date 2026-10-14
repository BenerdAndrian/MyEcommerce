public class ParcelItemDto
{
    public int OrderItemId { get; set; }

    public int ProductVariantId { get; set; }

    public int Quantity { get; set; }

    // Thông tin hiển thị (có khi load kèm ProductVariant)
    public string? Sku { get; set; }

    public string? ProductName { get; set; }
}
