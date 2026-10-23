public class OrderWarehouseItemDto
{
    public int Id { get; set; }
    public int OrderItemId { get; set; }
    public int ProductVariantId{set;get;}
    public int Quantity { get; set; }
    public OrderWarehouseItemType Type { get; set; }
    public int? ParentOrderWarehouseItemId { get; set; }
    // s15r: ghi chú của khách cho dòng hàng (OrderItem.CustomerNote)
    public string? CustomerNote { get; set; }
}