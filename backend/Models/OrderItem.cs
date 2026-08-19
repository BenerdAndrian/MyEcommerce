using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("OrderItem")]
    public class OrderItem
    {
        [Key]
        public int OrderItemID{set;get;}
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
       
    }
}