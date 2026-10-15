using System.Diagnostics.Eventing.Reader;
using es;

public class CheckoutResultDto
{
    public Guid CheckoutSessionId { get; set; }

    public UserAddressResponseDto UserAddress { get; set; } = null!;

    public List<CheckoutItem> CheckoutItems { get; set; } = [];

    public List<CheckoutShipmentCache> Shipments { get; set; } = [];

    public int PaymentMethodId { get; set; }

    public string PaymentMethodName { get; set; } = null!;

    public decimal TotalShippingFee { get; set; }

    // Bảo hiểm vận chuyển: khách chọn (checkbox); phí bảo hiểm đã nằm trong TotalShippingFee
    public bool ShippingInsuranceSelected { get; set; }

    // Tổng giá trị khai báo bảo hiểm (0 khi không chọn)
    public decimal InsuredValue { get; set; }

    public decimal DiscountShippingFee { get; set; }

    public decimal DiscountOnTotal { get; set; }

    public List<CheckoutPromotionCache> Promotions { get; set; } = [];

    public bool IsFreeShipping { get; set; }

    public List<GiftedItem> OrderGifted { get; set; } = [];

    public List<CheckoutPaymentMethodDto> PaymentMethods { get; set; } = [];

    public decimal TotalOrderSubtotal { get; set; }

    public decimal TotalPromotionAppliedOrderPrice { get; set; }
}

public class CheckoutItem
{
    public int CategoryId{set;get;}
    public int ProductId{set;get;}
    public int ProductVariantId { set; get; }
    public int TagId{set;get;}
    public string ProductName { set; get; } = null!;
    public string SKU{set;get;} =null!;

    public List<OptionValueDto> OptionValues { set; get; } = new();
    public int Quantity { set; get; }
    public string PrimaryProductImage { set; get; } = null!;
    public decimal UnitPrice { set; get; }
    public decimal SubTotal  => Quantity * UnitPrice;
    public bool IsRequiredSeparateParcel{set;get;}
    public List<PromotionResultDto>? Promotions{set;get;}
    public decimal? DiscountAmount  { set; get; }
    // Snapshot thuần (không phải entity EF) để serialize Redis không bị vòng tham chiếu
    public PackagingSnapshot? PackagingSpec{set;get;}
    public decimal? PromotionTotalUnitPrice { set; get; }
    public List<GiftedItem>? CheckoutItemGifted { set; get; }

}

