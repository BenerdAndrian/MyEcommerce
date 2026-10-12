public class CheckoutSession
{
  public Guid CheckoutSessionId { get; set; }
  public List<AlignedPromotion> AutoPromotions { get; set; } = [];
  public UserAddress? UserAddress { get; set; }
  public UserLocationSnapshot UserLocationSnapshot { set; get; } = null!;

  public List<CheckoutItem> CheckoutItems { get; set; } = [];

  public List<CheckoutShipmentCache> Shipments { get; set; } = [];
  // Snapshot của config tại thời điểm checkout
  public ShippingSystemConfigSnapshot ShippingSystemConfig { get; set; } = null!;

  public ParcelSystemConfigSnapshot ParcelSystemConfig { get; set; } = null!;

  public int ShippingMethodId { get; set; }

  public string ShippingMethodName { get; set; } = null!;

  public int PaymentMethodId { get; set; }
  public string PaymentMethodCode{set;get;}
  public bool IsOnlinePayment{set;get;}

  public string PaymentMethodName { get; set; } = null!;

  public decimal TotalShippingFee { get; set; }

  public decimal DiscountShippingFee { get; set; }

  public decimal DiscountOnTotal { get; set; }

  public List<CheckoutPromotionCache>? Promotions { get; set; }

  public List<UserAppliedPromotionCache>? UserAppliedPromotions { get; set; }

  public List<GiftedItem>? OrderGifted { get; set; }

  public decimal TotalOrderSubtotal { get; set; }

  public decimal TotalPromotionAppliedOrderPrice { get; set; }

  public CheckoutSessionStatus CheckoutSessionStatus { get; set; }

  public List<CheckoutChange> Changes { get; set; } = [];

  public DateTime CreatedAt { get; set; }

  // Shipping rate cache
  public DateTime? ShippingRateCalculatedAt { get; set; }
}