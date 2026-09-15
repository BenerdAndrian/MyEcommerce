using System.Diagnostics.Eventing.Reader;
using es;

public class CheckoutResultDto
{
    public Guid CheckoutSessionId{set;get;}
    public UserAddressResponseDto? UserAddress { get; set; }

    public List<CheckoutItem> CheckoutItems { get; set; } = [];

    public List<CheckoutShipmentDto> Shipments { get; set; } = [];

    public int ShippingMethodId { get; set; }
    public string ShippingMethodName { get; set; } = null!;

    public int PaymentMethodId { get; set; }
    public string PaymentMethodName { get; set; } = null!;

    public decimal TotalShippingFee { get; set; }
    public decimal DiscountShippingFee { get; set; }

    public decimal DiscountOnTotal { get; set; }

    public List<Promotion>? Promotions{set;get;}

    public List<GiftedItem>? OrderGifted { get; set; }

    public List<CheckoutPaymentMethodDto> PaymentMethods{set;get;}=null!;
    public List<CheckoutShipmentMethodDto> ShipmentMethods{set;get;} =null!;
    
    public decimal TotalOrderSubtotal{set;get;}
    public decimal TotalPromotionAppliedOrderPrice { get; set; }
}


public class CheckoutItem
{
    public int CategoryId{set;get;}
    public int ProductId{set;get;}
    public int ProductVariantId { set; get; }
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
    public decimal? PromotionTotalUnitPrice { set; get; }
    public List<GiftedItem>? CheckoutItemGifted { set; get; }

}

