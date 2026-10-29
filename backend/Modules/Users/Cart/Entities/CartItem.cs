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

        // s15r: add-on khách chọn cho dòng này (một bộ cho cả dòng — v1)
        public virtual ICollection<CartItemAddOn> AddOns{set;get;} = new List<CartItemAddOn>();

        // s15v 1d-online: tùy chọn chế biến của dòng (CartLines.cs); ModifierKey = khóa lựa chọn đã giải, cùng món khác khóa = dòng khác
        [System.ComponentModel.DataAnnotations.StringLength(400)]
        public string ModifierKey{set;get;} = "";
        public virtual ICollection<CartItemModifier> Modifiers{set;get;} = new List<CartItemModifier>();

    }
}