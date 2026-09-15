public class WarehouseReconcileInput
{
    public int WarehouseId { get; set; }

    public List<WarehouseAllocationItemInput> Items { get; set; } = [];
}

public class WarehouseAllocationItemInput
{
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; }
}