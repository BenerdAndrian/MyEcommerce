public class CheckoutSession
{
  public Guid CheckoutSessionId { get; set; }
  // Chủ session; key Redis cũng gắn userId (RedisKeys.CheckoutSession)
  public int UserId { get; set; }
  // Tiền tệ của mọi số tiền trong session (= tiền tệ của order, StoreCurrencyOptions.BaseCurrency)
  public string Currency { get; set; } = string.Empty;
  // Checkout từ giỏ hàng: đặt hàng xong xóa các cart item đã mua
  public bool IsFromCart { get; set; }
  // s15v O3-2: phiên quầy tạo hộ khách (đơn chờ giao tới nhà) — cửa hàng + ca; null = khách tự checkout online
  public int? CounterStoreId { get; set; }
  public int? CounterShiftId { get; set; }
  // Voucher/coupon user đã áp dụng; dùng lại khi đặt hàng để evaluate lại bằng PromotionEngine
  public List<PromotionImplementation> UserAppliedImplementations { get; set; } = [];
  public List<AlignedPromotion> AutoPromotions { get; set; } = [];
  public UserAddress? UserAddress { get; set; }

  // s15v CC1a: giao tận nơi (mặc định) hay nhận tại cửa hàng; nhận tại cửa hàng thì phương án / phí lấy theo PickupStoreId
  public FulfilmentMethod FulfilmentMethod { get; set; }
  public int? PickupStoreId { get; set; }
  public PickupStoreSnapshot? PickupStore { get; set; }
  // Người nhận tại quầy (mặc định lấy từ địa chỉ / hồ sơ khách)
  public string? PickupContactName { get; set; }
  public string? PickupContactPhone { get; set; }
  // s15v F&B 1b+: phiên tự mở ở nhận tại cửa hàng vì giao tận nơi không được (lý do cho khách); về giao tận nơi thành công → null
  public string? DeliveryUnavailableReason { get; set; }
  // COD (design/cod.md): vì sao phiên này không được chọn COD (null = được); tính lại mỗi lần lưu phiên
  public string? CodUnavailableReason { get; set; }
  // COD: phí thu hộ khách trả (0 khi không chọn COD / shop chịu). Luôn: TotalPromotionAppliedOrderPrice = tổng trước phí + CodFeeAmount
  public decimal CodFeeAmount { get; set; }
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

  // Khách chọn mua bảo hiểm vận chuyển (ShippingInsurance); mặc định không
  public bool ShippingInsuranceSelected { get; set; }

  public decimal DiscountShippingFee { get; set; }

  public decimal DiscountOnTotal { get; set; }

  public List<CheckoutPromotionCache>? Promotions { get; set; }

  public List<UserAppliedPromotionCache>? UserAppliedPromotions { get; set; }

  public List<GiftedItem>? OrderGifted { get; set; }
  // Kết quả PromotionEngine gần nhất; dùng để áp reward shipping khi tính lại phí ship
  public PromotionEvaluationResultDto? LastPromotionEvaluation { get; set; }

  public decimal TotalOrderSubtotal { get; set; }

  public decimal TotalPromotionAppliedOrderPrice { get; set; }

  // s15q: điểm khách chọn dùng + điều kiện lúc chọn (snapshot cài đặt Admin); tính lại phiên thì kẹp theo giới hạn
  public int LoyaltyPoints { get; set; }
  public decimal LoyaltyDiscountAmount { get; set; }
  public LoyaltyRedeemRules.Terms? LoyaltyTerms { get; set; }

  // s15r: ghi chú cả đơn của khách (OrderNoteRules); ghi chú từng dòng ở CheckoutItem.CustomerNote
  public string? CustomerNote { get; set; }

  // s15r: tổng add-on của các dòng (CheckoutItem.AddOns)
  public decimal AddOnAmount => CheckoutItems.Sum(x => x.AddOnAmount);

  public CheckoutSessionStatus CheckoutSessionStatus { get; set; }

  public DateTime CreatedAt { get; set; }

  // Shipping rate cache
  public DateTime? ShippingRateCalculatedAt { get; set; }
}