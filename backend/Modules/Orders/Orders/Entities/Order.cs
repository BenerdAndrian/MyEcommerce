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

        // Snapshot thông tin giao hàng
        public string ReceiverName { get; set; } = null!;
        public string ReceiverPhone { get; set; } = null!;
        public string ShippingAddress { get; set; } = null!;
        public int ShippingMethodId { set; get; }
        public double? UserAddressLatitude { get; set; }
        public double? UserAddressLongitude { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public virtual ICollection<OrderItem> OrderItems { get; set; }
            = new List<OrderItem>();
            
         public virtual ICollection<OrderWarehouse> OrderWarehouses { get; set; }
            = new List<OrderWarehouse>();
    }
}