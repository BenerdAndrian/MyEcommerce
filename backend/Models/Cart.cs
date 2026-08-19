using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Cart")]
    public class Cart
    {
        [Key]
        public int CartID{set;get;}
        public int UserID{set;get;}
        [ForeignKey("UserID")]
        public virtual User user{set;get;}
        public DateTime UpdatedAt{set;get;}

        public DateTime CreatedAt{set;get;}

        public virtual ICollection<CartItem> CartItems{set;get;} = new List<CartItem>();
       
    }
}