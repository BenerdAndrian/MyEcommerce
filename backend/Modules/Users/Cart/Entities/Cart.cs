using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Cart")]
    public class Cart : BaseEntity
    {
        
        public int UserID{set;get;}
        [ForeignKey("UserID")]
        public virtual User user{set;get;}

        public virtual ICollection<CartItem> CartItems{set;get;} = new List<CartItem>();
       
    }
}