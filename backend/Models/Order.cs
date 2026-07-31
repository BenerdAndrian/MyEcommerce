using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace es
{
    [Table("Order")]
    public class Order
    {
        [Key]
        public int OrderID{set;get;}
        public int UserID{set;get;}
        [ForeignKey("UserID")]
        public virtual User user{set;get;}

        public DateTime CreatedAt{set;get;}
       
    }
}