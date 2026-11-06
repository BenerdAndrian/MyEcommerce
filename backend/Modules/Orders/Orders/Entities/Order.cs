using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Order")]
    public class Order : BaseEntity
    {

        // null = khách vãng lai mua tại cửa hàng (POS O4, user 2026-10-27); đơn online luôn có khách
        public int? UserID { set; get; }
        [ForeignKey("UserID")]
        public virtual User? user { set; get; }

        public OrderFulfillmentStatus OrderFulfillmentStatus { set; get; }
        public PaymentStatus PaymentStatus { set; get; }
        // POS (business rule 39): kênh bán + cửa hàng bán (null với đơn online). FK tới Stores khai báo trong module
        // Stores (OrderStoreConfiguration) để lõi không phụ thuộc module tùy chọn.
        public SalesChannel SalesChannel { set; get; }
        public int? StoreId { set; get; }
        // s15v CC1a: giao tận nơi (mặc định) / nhận tại cửa hàng PickupStoreId (FK khai báo ở module Stores)
        public FulfilmentMethod FulfilmentMethod { set; get; }
        public int? PickupStoreId { set; get; }
        // s15v O3-2 (§10.2): đơn ONLINE nhân viên cửa hàng đặt hộ khách (khách đã xác nhận bằng OTP) — cửa hàng + nhân viên hỗ trợ (KPI, đối soát)
        public int? AssistedByStoreId { set; get; }
        public int? AssistedByUserId { set; get; }
        public OrderReturnStatus OrderReturnStatus { set; get; }

        // Giá
        public decimal SubTotal { get; set; } //giá chưa có giá ship và áp khuyến mãi
        public decimal ShippingFee { get; set; }

        // Snapshot lựa chọn bảo hiểm vận chuyển của khách ở checkout (ShippingInsurance): báo giá lại khi
        // đổi địa chỉ, báo giá/mua label ở kho đều khai báo cùng giá trị. Mặc định false (đơn cũ: không bảo hiểm).
        public bool ShippingInsuranceSelected { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal TotalAmount { get; set; } //tổng giá sau khi áp khuyến mãi và giá ship
        // s15q: điểm thưởng đã dùng cho đơn (snapshot giá trị 1 điểm) và số tiền được giảm (đã trừ trong TotalAmount)
        public int LoyaltyPointsUsed { get; set; }
        public int LoyaltyPointValue { get; set; }
        public decimal LoyaltyDiscountAmount { get; set; }
        // s15r: tổng add-on (giá đầy đủ, ngoài khuyến mại; đã cộng trong TotalAmount, CheckoutPricing.CalculateOrderTotal)
        public decimal AddOnAmount { get; set; }
        // s15v phụ phí tại cửa hàng (user 2026-10-30, design/dine-in.md §3), đã cộng trong TotalAmount, chia theo dòng ở OrderItem:
        // ServiceCharge* = PHÍ PHỤC VỤ THÊM (quản lý thỏa thuận với khách; hủy món không hoàn); HolidaySurcharge* = phụ phí ngày lễ (hủy món hoàn theo phần)
        public int ServiceChargePercent { get; set; }
        public decimal ServiceChargeAmount { get; set; }
        public int HolidaySurchargePercent { get; set; }
        public decimal HolidaySurchargeAmount { get; set; }
        // COD: phí thu hộ khách trả (shop đặt; 0 = shop chịu) — đã nằm trong TotalAmount, chia cho dòng (OrderItem.CodFeeAmount)
        public decimal CodFeeAmount { get; set; }
        // COD: mức phí thu hộ (cố định + ‰) lúc đặt; đổi địa chỉ tính lại phí theo đúng mức này
        public decimal CodFeeFixedAmount { get; set; }
        public int CodFeePerMille { get; set; }
        // ISO 4217 của mọi số tiền trong order (StoreCurrencyOptions.BaseCurrency lúc đặt)
        public string Currency { get; set; } = "VND";

        // Kết quả PromotionEngine lúc đặt hàng (JSON): đổi địa chỉ áp lại reward shipping theo
        // item mà không phải đánh giá lại voucher/coupon chính order này đang giữ chỗ
        public string? PromotionEvaluationJson { get; set; }

        // Snapshot thông tin giao hàng
        public string ReceiverName { get; set; } = null!;
        public string ReceiverPhone { get; set; } = null!;
        public string ShippingAddress { get; set; } = null!;
        public int ShippingMethodId { set; get; }
        public double? UserAddressLatitude { get; set; }
        public double? UserAddressLongitude { get; set; }

        // Snapshot có cấu trúc của địa chỉ giao hàng (để lấy rate với carrier khi đóng gói)
        public int ShippingCountryId { get; set; }
        public string? ShippingStateProvince { get; set; }
        public string? ShippingCity { get; set; }
        public string? ShippingPostalCode { get; set; }
        public string? ShippingProvinceName { get; set; }
        public string? ShippingWardName { get; set; }
        public string ShippingAddressDetail { get; set; } = null!;

        // s15r: ghi chú của khách cho cả đơn (OrderNoteRules); kho xem ở packing, không in lên hóa đơn
        [StringLength(OrderNoteRules.OrderNoteMaxLength)]
        public string? CustomerNote { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        // Hạn thanh toán online, chốt lúc tạo đơn từ BusinessSettings (null = COD/không trả trước,
        // hoặc đơn cũ trước khi có cột này). Đổi timeout sau đó không làm đổi hạn của đơn đã tạo.
        public DateTime? PaymentExpiresAt { get; set; }

        // Mốc vòng đời (OrderCompletionRules): carrier giao xong mọi warehouse /
        // khách bấm "đã nhận hàng" / đơn hoàn tất (mọi item đã chốt)
        public DateTime? DeliveredAt { get; set; }
        public DateTime? CustomerReceivedAt { get; set; }
        public DateTime? CompletedAt { get; set; }

        public virtual ICollection<OrderItem> OrderItems { get; set; }
            = new List<OrderItem>();

         public virtual ICollection<OrderWarehouse> OrderWarehouses { get; set; }
            = new List<OrderWarehouse>();
    }
}