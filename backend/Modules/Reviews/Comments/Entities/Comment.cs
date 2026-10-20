using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("Comment")]
    public class Comment : BaseEntity
    {
        

         public int ProductId{set;get;}
        [ForeignKey("ProductId")]
        public virtual Product Product{set;get;} = null!;

        public int UserId{set;get;}
        public User User{set;get;} = null!;

        [StringLength(200,MinimumLength = 1)]
        public string Content{set;get;} = null!;

        public int LikeCount{set;get;} = 0;

        public bool IsActive{set;get;} = true;
        // Comment của shop (tạo bởi Admin): hiển thị với tư cách shop, không cần điều kiện đã mua (user s13)
        public bool IsShopComment{set;get;}

        // Trả lời 1 cấp (user s14): null = bình luận gốc; có giá trị = trả lời của bình luận gốc đó.
        // Không trả lời một câu trả lời (service chặn). Cùng ProductId với bình luận gốc.
        public int? ParentCommentId{set;get;}
        public Comment? ParentComment{set;get;}
        public ICollection<Comment> Replies{set;get;} = new List<Comment>();

      

        public ICollection<CommentImage> CommentImages{set;get;} = new List<CommentImage>();
       
    }
}