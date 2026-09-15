using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("CommentImages")]
    public class CommentImage : Entity, IImageEntity
    {
       

        public int CommentId { set; get; }
        public virtual Comment Comment { set; get; } = null!;
      
    }
}