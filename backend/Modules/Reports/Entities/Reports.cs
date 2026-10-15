using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

// Một report MỞ cho mỗi đối tượng (TargetType + TargetId); mỗi người báo cáo là một UserReport (lý do riêng).
[Table("Reports")]
public class Report : Entity
{
    public ReportTargetType TargetType { get; set; }

    // Id của đối tượng theo TargetType (CommentId, ProductId)
    public int TargetId { get; set; }

    public ReportStatus ReportStatus { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? ResolvedAt { get; set; }

    public int? ResolvedByUserId { get; set; }

    [MaxLength(1000)]
    public string? ResolutionNote { get; set; }

    // Cũ (trước s13): lý do gắn với report; nay lý do nằm ở từng UserReport. Không dùng cho report mới.
    public int? ReportReasonTemplateId { get; set; }
    public ReportReasonTemplate? ReportReasonTemplate { get; set; }

    public ICollection<UserReport> UserReports { get; set; }
        = new List<UserReport>();
}
