public class EasyPostMultiParcelResponse
{
    public string ExternalOrderId { get; set; } = null!;

    public List<EasyPostMultiparcelShipmentResponse> Shipments { get; set; }
        = new();

    public List<ShipmentRateResult> Rates { get; set; }
        = new();
}

public class EasyPostMultiparcelShipmentResponse
{
    public int OrderWarehouseShipmentParcelId { get; set; }

    public string ExternalShipmentId { get; set; } = null!;
}