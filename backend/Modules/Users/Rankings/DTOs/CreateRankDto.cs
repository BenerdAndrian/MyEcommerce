public class CreateRankDto
{
    public string RankName { set; get; } = null!;
    public int RequiredPoints { set; get; }
    public int? ExpirationDays { set; get; }
}