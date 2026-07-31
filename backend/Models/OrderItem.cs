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
        public virtual Order Order{set;get;}
        
        public int ProductID{set;get;}
        [ForeignKey("ProductID")]
        public virtual Product Product{set;get;}
        public int Quantity{set;get;}
        public decimal UnitPrice{set;get;}
       
    }
}