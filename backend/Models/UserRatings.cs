using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("UserRatings")]
    public class UserRating
    {
        [Key]
        public int RatingId { set; get; }

        public int UserId { set; get; }
        public virtual User User{set;get;} = null!;
        public int ProductId { set; get; }
        public virtual Product Product {set;get;} = null!;
        public int RatingLevel { set; get; }

        public DateTime CreateAt{set;get;}
        public DateTime UpdateAt{set;get;}
       
    }
}