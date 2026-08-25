using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Rating")]
    public class Rating
    {
        [Key]
        public int RatingID{set;get;}
        public int UserID{set;get;}
        [ForeignKey("UserID")]
        public virtual User user{set;get;}

         public int ProductID{set;get;}
        [ForeignKey("ProductID")]
        public virtual Product Product{set;get;}

        public int Score{set;get;}

        public DateTime CreatedAt{set;get;}

        public DateTime? UpdatedAt{set;get;}
       
    }
}