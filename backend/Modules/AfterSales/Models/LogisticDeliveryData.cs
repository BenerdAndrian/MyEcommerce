public class LogisticDeliveryData
{
    public List<DeliveryWarehouseDto> Warehouses { get; set; } = [];

    public UserAddress UserAddress { get; set; } = null!;

}

public class DeliveryWarehouseDto
{
    public int WarehouseId { get; set; }

    public string WarehouseName { get; set; } = string.Empty;

    public List<DeliveryShipmentDto> Shipments { get; set; } = [];
}

public class DeliveryShipmentDto
{
    public int ShipmentId { get; set; }

    public int ShipmentNumber { get; set; }

    public LabelPurchaseStatus LabelPurchaseStatus { get; set; }

    public ShipmentPackingStatus ShipmentPackingStatus { get; set; }

    public string? LabelUrl { get; set; }

    public string? TrackingCode { get; set; }

    public string? Carrier { get; set; }

    public string? Service { get; set; }

    public DateTime? LabelPurchasedAt { get; set; }

    public List<ShippingRateResponse>? AvailableRates { get; set; }

    public PurchasedShippingRateDto? PurchasedRate { get; set; }

    public List<DeliveryParcelInfo> Parcels{set;get;}
}

public class DeliveryParcelInfo
{
    public int ParcelId { get; set; }

    public decimal Weight { get; set; }
    public decimal Width { get; set; }
    public decimal Length { get; set; }
    public decimal Height { get; set; }

    public List<DeliveryParcelItemInfo> Items { get; set; } = [];
}

public class DeliveryParcelItemInfo
{
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; }
}