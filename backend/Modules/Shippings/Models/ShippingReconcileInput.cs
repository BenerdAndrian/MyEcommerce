public class ShippingReconcileInput
{
    public List<ShippingShipmentReconcileInput>
        Shipments { get; set; } = [];

    public ShippingSystemConfigSnapshot
        ShippingSystemConfig { get; set; } = null!;

    public DateTime? ShippingRateCalculatedAt { get; set; }

    public bool ForceRateValidation { get; set; }
}

public class ShippingShipmentReconcileInput
{
    public int WarehouseId { get; set; }

    public int ShipmentNumber { get; set; }

    public List<ShippingMethodReconcileInput>
        ShippingMethods { get; set; } = [];

    public List<ShippingRateReconcileInput>
        ShippingRates { get; set; } = [];
}
public class ShippingRateReconcileInput
{
    public int ShippingMethodId { get; set; }

    public string ShippingCode { get; set; } = null!;

    public decimal Rate { get; set; }

    public DateTime? EstimatedDeliveryDate { get; set; }
}