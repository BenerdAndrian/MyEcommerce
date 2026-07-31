using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("CartItem")]
    public class CartItem
    {
        [Key]
        public int CartItemID{set;get;}
        public int CartID{set;get;}
        [ForeignKey("CartID")]
        public virtual Cart cart{set;get;}

         public int ProductID{set;get;}
        [ForeignKey("ProductID")]
        public virtual Product Product{set;get;}
        public int Quantity{set;get;}
       
    }
}