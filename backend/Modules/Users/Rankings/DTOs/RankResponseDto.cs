
public class RankResponseDto
{
    public int RankId { set; get; }
    public string RankName { set; get; } = null!;
    public int RequiredPoints { set; get; }
    public int? ExpirationDays { set; get; }
    public bool IsActive { set; get; }
}