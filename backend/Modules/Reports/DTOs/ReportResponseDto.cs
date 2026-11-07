public class ReportResponseDto
{
    public int ReportId { set; get; }
    public ReportTargetType TargetType { set; get; }
    public int TargetId { set; get; }
    public ReportStatus Status { set; get; }
    public DateTime CreatedAt { set; get; }
    public int ReporterCount { set; get; }
    public List<ReporterDto> Reporters { set; get; } = [];
    public DateTime? ResolvedAt { set; get; }
    public int? ResolvedByUserId { set; get; }
    // Tên đăng nhập nhân viên xử lý (chỉ điền cho màn hình admin; null = người dùng không còn → hiện #id)
    public string? ResolvedByUserName { set; get; }
    public string? ResolutionNote { set; get; }
}

public class ReporterDto
{
    public int UserId { set; get; }
    public string UserName { set; get; } = null!;
    public string? AvatarUrl { set; get; }
    public int? ReportReasonTemplateId { set; get; }
    public string? ReasonTitle { set; get; }
    public string? Note { set; get; }
    public DateTime CreatedAt { set; get; }
}
