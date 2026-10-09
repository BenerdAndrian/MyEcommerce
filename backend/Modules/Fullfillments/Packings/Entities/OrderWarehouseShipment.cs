using System.ComponentModel.DataAnnotations.Schema;

[Table("OrderWarehouseShipments")]
public class OrderWarehouseShipment : Entity
{
    public int OrderWarehouseId { get; set; }

    public int ShipmentNumber { get; set; }
    
    public ShippingType ShippingType {set;get;} = ShippingType.DeliveryShipment;
    public OrderWarehouseShipmentStatus Status { get; set; }

    // Estimate/default snapshot
    public decimal CheckoutShippingCost { get; set; }

    public ShippingMethodType? CheckoutShippingMethod { get; set; }

    public string? CheckoutShippingMethodName { get; set; }

    // Actual/current selection
    public ShippingMethodType? SelectedShippingMethod { get; set; }

    public string? SelectedCarrier { get; set; }

    public decimal? ActualShippingRate { get; set; }

    public string? ActualShippingCurrency { get; set; }

    public int? ActualDeliveryDays { get; set; }

    public bool? ActualDeliveryDateGuaranteed { get; set; }

    public DateTime? RateSelectedAt { get; set; }

    public string? FulfillmentShippingMethodName { get; set; }
    public LabelPurchaseStatus LabelPurchaseStatus { get; set; }

    public int? AftersaleId{set;get;}
    public virtual AfterSales? Aftersale{set;get;}
    public ShipmentPackingStatus ShipmentPackingStatus { get; set; }

    public string? Carrier { get; set; }

    public string? Service { get; set; }

    public string? TrackingCode { get; set; }

    public string? LabelUrl { get; set; }

    public DateTime? LabelPurchasedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public bool IsManuallyAdjusted { get; set; }

    // ==========================================
    // LINK TO DEFAULT / ESTIMATE
    // ==========================================

    public int? SourceEstimateShipmentId { get; set; }

    public virtual EstimatedShipment? SourceEstimateShipment
        { get; set; }

    // ==========================================
    // NAVIGATION
    // ==========================================

    public virtual OrderWarehouse OrderWarehouse { get; set; }
        = null!;

    public ICollection<Parcel> Parcels { get; set; }
        = new List<Parcel>();
}