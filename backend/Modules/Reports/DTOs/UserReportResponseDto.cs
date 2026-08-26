public class UserReportResponseDto
{

    public int UserId { set; get; }
    public string UserName { set; get; } = null!;
    public string AvatarUrl { set; get; } = null!;
    public List<UserReportDto> UserReports{set;get;} =null!;
}

public class UserReportDto
{
    public int ReportId { set; get; }
    public int TargetId { set; get; }
    public string TargetName { set; get; } = null!;
    public string ReportTitle { set; get; } = null!;
    public string ReportMessage { set; get; } = null!;
    public string Data { set; get; } = null!;
    public ReportStatus Status { set; get; }
}