
public class ShipmentManagementModelData
{
    public int OrderWarehouseId { get; set; }

    public int ShipmentId { get; set; }

    public string? TrackingNumber { get; set; }

    public string? LabelUrl { get; set; }

    public bool IsManuallyAdjusted { get; set; }

    // Rates vừa lấy từ provider (null nếu cache rate đã hết hạn)
    public ShippingRateResponse? AvailableRates { get; set; }

    // Rate đã thực sự mua label
    public PurchasedShippingRateDto? PurchasedRate { get; set; }

    // Rate snapshot tại checkout
    public CheckoutShippingInfoDto? CheckoutRate { get; set; }

    public string? WarehouseName { get; set; }

    // Địa chỉ giao hàng snapshot của order
    public string? ShippingAddress { get; set; }

    public List<ParcelDto> Parcels { get; set; } = [];

    public DateTime? LabelPurchasedAt { get; set; }

    public OrderWarehouseShipmentStatus ShippingStatus { get; set; }
    
}

public class PurchasedShippingRateDto
{
    public string? ExternalOrderId { get; set; }

    public ShippingMethodType Method { get; set; }

    public string Service { get; set; } = string.Empty;

    public string Carrier { get; set; } = string.Empty;

    public decimal Rate { get; set; }

    public string Currency { get; set; } = string.Empty;

    public int? DeliveryDays { get; set; }

    public bool DeliveryDateGuaranteed { get; set; }

    public List<PurchasedParcelRateDto> Parcels { get; set; } = [];
}
public class PurchasedParcelRateDto
{
    public int ParcelId { get; set; }

    public string ExternalShipmentId { get; set; } = null!;

    public string ExternalRateId { get; set; } = null!;

    public decimal Rate { get; set; }

    public string Currency { get; set; } = string.Empty;

    public string Carrier { get; set; } = string.Empty;

    public string Service { get; set; } = string.Empty;

    public string? TrackingNumber { get; set; }

    public string? TrackingUrl { get; set; }

    public string? LabelUrl { get; set; }
}