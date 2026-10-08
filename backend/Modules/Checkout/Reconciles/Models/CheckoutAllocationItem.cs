public class CheckoutAllocationItem
{
    public int ProductVariantId { get; set; }

    public int WarehouseId { get; set; }

    public int Quantity { get; set; }

    public InventorySnapshot Inventory { get; set; } = null!;
}