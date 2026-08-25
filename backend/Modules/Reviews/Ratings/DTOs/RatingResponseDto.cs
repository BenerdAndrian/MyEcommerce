public class RatingResponseDto
{
    public int RatingID { set; get; }
    public int ProductID { set; get; }
    public int Score { set; get; }
    public string Username{set;get;} = null!;
    public string? AvatarUrl{set;get;} = null!;
    public DateTime CreatedAt{set;get;}
    public DateTime? UpdatedAt{set;get;}
}