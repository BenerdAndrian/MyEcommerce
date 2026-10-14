using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Order")]
    public class Order : BaseEntity
    {

        public int UserID { set; get; }
        [ForeignKey("UserID")]
        public virtual User user { set; get; }

        public OrderFulfillmentStatus OrderFulfillmentStatus { set; get; }
        public PaymentStatus PaymentStatus { set; get; }
        public OrderReturnStatus OrderReturnStatus { set; get; }

        // Giá
        public decimal SubTotal { get; set; } //giá chưa có giá ship và áp khuyến mãi
        public decimal ShippingFee { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal TotalAmount { get; set; } //tổng giá sau khi áp khuyến mãi và giá ship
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

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public virtual ICollection<OrderItem> OrderItems { get; set; }
            = new List<OrderItem>();
            
         public virtual ICollection<OrderWarehouse> OrderWarehouses { get; set; }
            = new List<OrderWarehouse>();
    }
}