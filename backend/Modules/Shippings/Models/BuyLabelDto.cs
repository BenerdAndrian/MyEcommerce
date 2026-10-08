public class BuyLabelRequest
{
    public int? OrderWarehouseShipmentId { get; set; }

    public string? ExternalOrderId { get; set; }

    public List<ParcelBuyLabelRequest> Parcels { get; set; } = [];
}

public class ParcelBuyLabelRequest
{
    public int ParcelId { get; set; }

    public string ExternalShipmentId { get; set; } = null!;

    public string ExternalRateId { get; set; } = null!;

    public LabelBuyRequestBody? RequestBody { get; set; }
}

public class LabelBuyRequestBody
{
    public string Carrier { get; set; } = null!;

    public string Service { get; set; } = null!;
}