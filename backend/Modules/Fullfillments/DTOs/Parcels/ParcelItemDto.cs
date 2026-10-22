public class ParcelItemDto
{
    public int OrderItemId { get; set; }

    public int ProductVariantId { get; set; }

    public int Quantity { get; set; }

    // P4: đã quét / còn phải quét
    public int ScannedQuantity { get; set; }

    public string? Barcode { get; set; }

    // Thông tin hiển thị (có khi load kèm ProductVariant)
    public string? Sku { get; set; }

    public string? ProductName { get; set; }
}
