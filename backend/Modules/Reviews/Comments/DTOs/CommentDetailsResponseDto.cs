public class CommentDetailsResponseDto
{
    public int CommentId{set;get;}
    public int ProductId{set;get;}
    public string ProductName{set;get;} = null!;
    public string UserName{set;get;} = null!;
    public string content{set;get;} = null!;
    public int LikeCount{set;get;}
    public int ImageCount{set;get;}
    public DateTime CreatedAt{set;get;}
    public DateTime? UpdatedAt{set;get;}
    public List<string> Images{set;get;} =null!;
}