using System.Diagnostics.Eventing.Reader;
using es;

public class CheckoutResultDto
{
    public Guid CheckoutSessionId { get; set; }

    public UserAddressResponseDto UserAddress { get; set; } = null!;

    // s15v CC1a: giao tận nơi / nhận tại cửa hàng (+ cửa hàng, người nhận tại quầy)
    public FulfilmentMethod FulfilmentMethod { get; set; }
    public PickupStoreSnapshot? PickupStore { get; set; }
    public string? PickupContactName { get; set; }
    public string? PickupContactPhone { get; set; }
    // s15v F&B 1b+: có giá trị = giao tận nơi hiện không được (vì sao), phiên đang ở nhận tại cửa hàng
    public string? DeliveryUnavailableReason { get; set; }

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

    // s15q: điểm thưởng đang dùng + lựa chọn dùng điểm của khách
    public int LoyaltyPointsUsed { get; set; }
    public decimal LoyaltyDiscountAmount { get; set; }
    public CheckoutLoyaltyOptionsDto? Loyalty { get; set; }

    // s15r: ghi chú cả đơn (tối đa 500); ghi chú từng dòng ở CheckoutItems[].CustomerNote (tối đa 200)
    public string? CustomerNote { get; set; }

    // s15r: tổng add-on (đã cộng trong TotalPromotionAppliedOrderPrice)
    public decimal AddOnAmount { get; set; }

    // COD: phí thu hộ khách trả (đã cộng trong TotalPromotionAppliedOrderPrice); 0 = không chọn COD / shop chịu
    public decimal CodFeeAmount { get; set; }
}

public class CheckoutItem
{
    // s15v 1d-online: định danh dòng trong phiên (1..n); một dòng = một cấu hình đồng nhất (cùng món nhiều dòng được)
    public int LineId { set; get; }
    // Dòng giỏ tạo ra dòng này (checkout từ giỏ: đặt xong xóa đúng dòng giỏ); null = mua ngay / quầy
    public int? CartItemId { set; get; }
    // Tùy chọn chế biến đã giải (gồm mặc định) + nhãn hiển thị "Nhóm: Lựa chọn"
    public List<int> ModifierOptionIds { set; get; } = [];
    public List<string> Modifiers { set; get; } = [];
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
    // s15r: ghi chú của khách cho dòng này; item chỉ tạo 1 lần lúc mở session nên tính lại không làm mất
    public string? CustomerNote { set; get; }
    // s15r: add-on đã kiểm + tính tiền của dòng (giá đầy đủ, ngoài khuyến mại); đặt hàng kiểm lại theo DB
    public List<CheckoutItemAddOn> AddOns { set; get; } = [];
    public decimal AddOnAmount => AddOns.Sum(x => x.Amount);

}



// s15q: khách xem được bao nhiêu điểm, dùng tối đa bao nhiêu cho đơn này, giá trị quy đổi (cài đặt Admin)
public class CheckoutLoyaltyOptionsDto
{
    public bool Enabled { get; set; }
    public int SpendablePoints { get; set; }
    public int PointValue { get; set; }
    public int MaxRedeemPercent { get; set; }
    public int MinPoints { get; set; }
    public int MaxUsablePoints { get; set; }
    public string ApplyOrder { get; set; } = "";
    public int PointsUsed { get; set; }
    public decimal DiscountAmount { get; set; }
}

public class ApplyLoyaltyPointsRequest
{
    public int Points { get; set; }
}
