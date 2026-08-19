using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("UserFavoriteProduct")]
    public class UserFavoriteProduct
    {
        [Key]
        public int UserID { set; get; }
        [ForeignKey("UserID")]
        public virtual User user { set; get; }
        public int ProductID { set; get; }
        [ForeignKey("ProductID")]
        public virtual Product Product { set; get; }

    }
}