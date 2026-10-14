public class ShippingPurchaseVoidRequest
{
    public int? OrderWarehouseShipmentId { get; set; }

    public string? ExternalOrderId { get; set; }
    public string Carrier{set;get;}

    // Mã shop của kho ở provider (null = mặc định)
    public string? ProviderShopId { get; set; }

    public List<ParcelShipmentVoidRequest> Parcels { get; set; } = [];
}

public class ParcelShipmentVoidRequest
{
    public int ParcelId { get; set; }

    public string? TrackingCode{set;get;}

    public string ExternalShipmentId { get; set; } = null!;

    public string ExternalRateId { get; set; } = null!;

}
