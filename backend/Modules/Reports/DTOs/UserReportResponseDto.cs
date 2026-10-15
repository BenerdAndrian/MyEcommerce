// Admin: các report một user đã gửi
public class UserReportResponseDto
{
    public int UserId { set; get; }
    public string UserName { set; get; } = null!;
    public string? AvatarUrl { set; get; }
    public List<ReportResponseDto> Reports { set; get; } = [];
}
