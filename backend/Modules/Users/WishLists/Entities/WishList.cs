using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("WishLists")]
    public class WishList
    {
        [Key]
        public int WishItemId { set; get; }
        public int ProductId{set;get;}
        public virtual Product Product{set;get;}=null!;
        public int UserId{set;get;}
        public virtual User User{set;get;}=null!;

    }
}