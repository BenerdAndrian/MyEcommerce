public class InventoryReconcileInput
{
    public int ProductVariantId { get; set; }

    public int WarehouseId { get; set; }

    public int Quantity { get; set; }

    public int OnHand { get; set; }

    public int Reserved { get; set; }

    public int Available { get; set; }
}

public class InventorySnapshot
{
    public int ProductVariantId { get; set; }

    public int WarehouseId { get; set; }

    public int OnHand { get; set; }

    public int Reserved { get; set; }

    public int Available { get; set; }
}