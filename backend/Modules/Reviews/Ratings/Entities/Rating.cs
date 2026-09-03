using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Rating")]
    public class Rating : BaseEntity
    {
       
        public int UserID{set;get;}
        [ForeignKey("UserID")]
        public virtual User user{set;get;} = null!;

         public int ProductID{set;get;}
        [ForeignKey("ProductID")]
        public virtual Product Product{set;get;} = null!;

        public int Score{set;get;}

    
       
    }
}