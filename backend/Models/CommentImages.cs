using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("CommentImages")]
    public class CommentImage
    {
        [Key]
        public int CommentImageId { set; get; }

        public int CommentId { set; get; }
        public virtual Comment Comment { set; get; } = null!;
        public string ImageUrl { set; get; } = null!;
        public string PublicId{set;get;}=null!;
    }
}