using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

[Table("OrderWarehouseShipments")]
public class OrderWarehouseShipment : Entity
{
    public int OrderWarehouseId { get; set; }

    public int ShipmentNumber { get; set; }
    
    public ShippingType ShippingType {set;get;} = ShippingType.DeliveryShipment;
    public OrderWarehouseShipmentStatus Status { get; set; }

    // Estimate/default snapshot
    // Phần phí ship (sau reward) khách đã trả cho các item của shipment này, tiền tệ của order
    public decimal CheckoutShippingCost { get; set; }

    // Rate cả shipment lúc checkout (đã quy đổi sang tiền tệ của order, trước reward)
    public decimal? CheckoutShippingRate { get; set; }

    // Rate gốc của provider + tỷ giá đã dùng để quy đổi (audit)
    public decimal? CheckoutOriginalShippingRate { get; set; }
    public string? CheckoutOriginalShippingCurrency { get; set; }
    // Cùng precision với ExchangeRate.Rate (tỷ giá VND→USD rất nhỏ, (18,2) sẽ thành 0)
    [Precision(28, 10)]
    public decimal? CheckoutExchangeRate { get; set; }
    public string? CheckoutExchangeRateSource { get; set; }
    public DateTime? CheckoutExchangeRateEffectiveAt { get; set; }
    public int? CheckoutExchangeRateId { get; set; }

    public ShippingMethodType? CheckoutShippingMethod { get; set; }

    public string? CheckoutShippingMethodName { get; set; }

    // Snapshot rate khách đã chọn lúc checkout (để so với rate mua label thực tế)
    public string? CheckoutCarrier { get; set; }
    public string? CheckoutService { get; set; }
    public int? CheckoutDeliveryDays { get; set; }
    public string? CheckoutShippingCurrency { get; set; }
    public bool? CheckoutDeliveryDateGuaranteed { get; set; }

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
    // Provider dùng để mua label (mã adapter: GHN/EasyPost), ghi ở bước ý định trước khi gọi provider;
    // đối soát/hủy/tracking dùng lại đúng provider này. null = shipment cũ (EasyPost).
    public string? ShippingProviderCode { get; set; }

    public int? AftersaleId{set;get;}
    public virtual AfterSales? Aftersale{set;get;}
    // Vai trò trong after-sale (null = shipment giao hàng của đơn gốc)
    public AfterSaleShipmentPurpose? AfterSalePurpose { get; set; }
    public ShipmentPackingStatus ShipmentPackingStatus { get; set; }

    public string? Carrier { get; set; }

    public string? Service { get; set; }

    public string? TrackingCode { get; set; }

    public string? LabelUrl { get; set; }

    public DateTime? LabelPurchasedAt { get; set; }

    // ⚙️ Lần báo "hãng chưa lấy hàng" gần nhất (ShipmentPickupDelayService). Báo lại khi mua label mới (< LabelPurchasedAt)
    public DateTime? PickupDelayAlertedAt { get; set; }

    // ⚙️ DF6: lần nhắc "giao thất bại chưa xử lý" (một lần mỗi shipment)
    public DateTime? FailedDeliveryRemindedAt { get; set; }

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

    // Mapping với shipment/rate bên provider (EasyPost)
    public ICollection<OrderWarehouseShipmentProvider> ProviderMappings { get; set; }
        = new List<OrderWarehouseShipmentProvider>();
}