public class WarehouseReconcileResult
{
    public int WarehouseId { get; set; }

    public bool IsChanged { get; set; }

    public bool IsUnavailable { get; set; }

    public bool IsShippingAffected { get; set; }

    public List<WarehouseChangeType> Changes { get; set; } = [];
}