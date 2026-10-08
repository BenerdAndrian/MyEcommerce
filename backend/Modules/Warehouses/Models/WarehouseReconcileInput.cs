public class WarehouseReconcileInput
{
    public int WarehouseId { get; set; }

    public string WarehouseName { get; set; } = null!;

    public bool IsActive { get; set; }

    public AddressSnapshot Address { get; set; } = null!;

    // sau này nếu có
    // public List<int> ShippingMethodIds { get; set; } = [];
}