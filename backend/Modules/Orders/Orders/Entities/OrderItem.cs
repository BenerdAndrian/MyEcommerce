using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("OrderItem")]
    public class OrderItem : Entity
    {

        public int OrderID{set;get;}
        [ForeignKey("OrderID")]
        public virtual Order Order{set;get;} = null!;

        public int ProductVariantID{set;get;}
        [ForeignKey("ProductVariantID")]
        public virtual ProductVariants ProductVariants{set;get;} = null!;
        public int Quantity{set;get;}
        public int WarehouseId{set;get;}
        public virtual Warehouse Warehouse{set;get;} = null!;
        public decimal UnitPrice{set;get;}

        public decimal TotalPrice => UnitPrice * Quantity;

        // Quà tặng của promotion (decision 10): UnitPrice = 0, không có giá trị hoàn tiền
        public bool IsGift{set;get;}
        public int? GiftPromotionId{set;get;}

        // Vòng đời nhận hàng / after-sale của item (decision 8)
        public OrderItemReceiptStatus ReceiptStatus{set;get;} = OrderItemReceiptStatus.AwaitingDelivery;
        public DateTime? DeliveredAt{set;get;}
        public DateTime? AfterSalesDeadline{set;get;}
        public DateTime? ReceiptConfirmedAt{set;get;}
        // Số lượng đã trả (return được kiểm định đạt)
        public int ReturnedQuantity{set;get;}

    }
}
