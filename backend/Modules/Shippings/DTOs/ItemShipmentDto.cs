using es;

public class ItemShipmentDto
{
    public Guid FulfillmentShipmentId { get; set; }

    public int WarehouseId { get; set; }

    public string WarehouseName { get; set; } = null!;

    public AddressSnapshot WarehouseAddress { get; set; } = null!;

    public int ShipmentNumber { get; set; }

    public int Quantity { get; set; }

    public ShippingRateResponse ShippingResponse { get; set; } = new();

    public List<ShippingMethodReconcileInput> ShippingMethods { get; set; } = [];

    public List<ShippingRateReconcileInput> ShippingRates { get; set; } = [];
}

