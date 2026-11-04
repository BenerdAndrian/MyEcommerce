public class CommentDetailsResponseDto
{
    public int CommentId{set;get;}
    public int ProductId{set;get;}
    public string ProductName{set;get;} = null!;
    public string UserName{set;get;} = null!;
    // true: comment của shop (frontend hiển thị tên/huy hiệu shop thay cho tài khoản Admin)
    public bool IsShopComment{set;get;}
    public bool IsActive { get; set; }
    public string content{set;get;} = null!;
    public int LikeCount{set;get;}
    public int ImageCount{set;get;}
    public DateTime CreatedAt{set;get;}
    public DateTime? UpdatedAt{set;get;}
    public List<string> Images{set;get;} =null!;
    public int? ParentCommentId{set;get;}
    public List<CommentResponseDto> Replies{set;get;} = new();
}
