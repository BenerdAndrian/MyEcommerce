public class UserRankResponseDto
{
    public int UserRankId{set;get;}
    public int UserId{set;get;}
    public string Username{set;get;} = null!;
    public int RankId{set;get;}
    public string RankName{set;get;} = null!;
    public int CurrentPoints{set;get;}
    public DateTime? RecentUpRankAt{set;get;}
    public DateTime? RecentDownRankAt{set;get;}
    public DateTime ExpireAt{set;get;}
}