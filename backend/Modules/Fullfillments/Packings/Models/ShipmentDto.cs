public class ShipmentDto
{
    public int ShipmentId { get; set; }

    public int ShipmentNumber { get; set; }

    public DateTime CreatedAt { get; set; }

    public OrderWarehouseShipmentStatus Status { get; set; }

    public ShipmentPackingStatus PackingStatus { get; set; }

    public LabelPurchaseStatus LabelPurchaseStatus { get; set; }

    // Customer checkout
    public string CheckoutShippingMethod { get; set; } = null!;

    public decimal CheckoutShippingRate { get; set; }

    public string CheckoutCurrency { get; set; } = null!;

    // Current fulfillment decision
    public string? FulfillmentShippingMethod { get; set; }

    public decimal? FulfillmentShippingRate { get; set; }

    public string? FulfillmentCurrency { get; set; }

    public bool IsShippingPreferenceOverridden { get; set; }

    public string? ShippingOverrideReason { get; set; }

    // Current provider
    public string? ShippingProvider { get; set; }

    public string? ProviderShipmentId { get; set; }

    // Label
    public string? TrackingNumber { get; set; }

    public string? LabelUrl { get; set; }

    public DateTime? LabelPurchasedAt { get; set; }

    // Summary
    public int ParcelCount { get; set; }

    public int TotalItemQuantity { get; set; }

    public decimal TotalWeight { get; set; }

    // Cài đặt Packing.RequireScanBeforeConfirm = 1: phải quét đủ mới xác nhận (màn kho hiện tiến độ quét theo đó)
    public bool ScanRequired { get; set; }

    public List<ParcelDto> Parcels { get; set; } = [];
}