using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("CartItem")]
    public class CartItem : Entity
    {
      
        public int CartID{set;get;}
        [ForeignKey("CartID")]
        public virtual Cart cart{set;get;}

         public int ProductVariantID{set;get;}
        [ForeignKey("ProductVariantID")]
        public virtual ProductVariants ProductVariants{set;get;}
        public int Quantity{set;get;}
       
    }
}