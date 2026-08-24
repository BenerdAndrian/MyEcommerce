using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Comment")]
    public class Comment
    {
        [Key]
        public int CommentId{set;get;}

         public int ProductId{set;get;}
        [ForeignKey("ProductId")]
        public virtual Product Product{set;get;} = null!;

        public int UserId{set;get;}
        public User User{set;get;} = null!;

        [StringLength(200,MinimumLength = 1)]
        public string Content{set;get;} = null!;

        public int LikeCount{set;get;} = 0;

        public bool IsActive{set;get;} = true;

        public DateTime CreatedAt{set;get;}
        public DateTime? UpdatedAt{set;get;}

        public ICollection<CommentImage> CommentImages{set;get;} = new List<CommentImage>();
       
    }
}