using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("CommentLikes")]
    public class CommentLike : Entity
    {
       

        public int CommentId { set; get; }
        public virtual Comment Comment { set; get; } = null!;
        public int UserId { set; get; }
        [ForeignKey("UserId")]
        public virtual User User { set; get; } = null!;

    }
}