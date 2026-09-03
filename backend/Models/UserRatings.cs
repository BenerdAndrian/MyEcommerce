using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("UserRatings")]
    public class UserRating : BaseEntity
    {
       

        public int UserId { set; get; }
        public virtual User User{set;get;} = null!;
        public int ProductId { set; get; }
        public virtual Product Product {set;get;} = null!;
        public int RatingLevel { set; get; }

      
       
    }
}