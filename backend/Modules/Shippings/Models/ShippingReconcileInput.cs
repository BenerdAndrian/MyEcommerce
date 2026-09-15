public class ShippingReconcileInput
{
    public int ShippingMethodId { get; set; }

    public decimal ShippingFee { get; set; }

    public DateTime? ShippingRateCalculatedAt { get; set; }

    public List<ShippingShipmentReconcileInput> Shipments { get; set; } = [];
}

public class ShippingShipmentReconcileInput
{
    public int WarehouseId { get; set; }

    public decimal Weight { get; set; }

    public decimal Length { get; set; }
    public decimal Width { get; set; }
    public decimal Height { get; set; }
}