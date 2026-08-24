using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Comment")]
    public class Comment
    {
        [Key]
        public int CommentID{set;get;}

         public int ProductID{set;get;}
        [ForeignKey("ProductID")]
        public virtual Product Product{set;get;} = null!;

        public int UserId{set;get;}
        public User User{set;get;} = null!;

        [StringLength(200,MinimumLength = 1)]
        public string Content{set;get;} = null!;

        public bool IsActive{set;get;} = true;

        public DateTime CreatedAt{set;get;}
        public DateTime UpdatedAt{set;get;}
       
    }
}