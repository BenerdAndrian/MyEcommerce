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

      

        public ICollection<CommentImage> CommentImages{set;get;} = new List<CommentImage>();
       
    }
}