using es;
using System.ComponentModel.DataAnnotations.Schema;

// Một lần báo cáo của một người (unique ReportId + UserId)
[Table("UserReports")]
public class UserReport : Entity
{
    public int UserId { get; set; }
    public virtual User User { get; set; } = null!;
    public int ReportId { get; set; }
    public Report Report { get; set; } = null!;

    // Lý do có sẵn người báo cáo chọn (tuỳ chọn)
    public int? ReportReasonTemplateId { get; set; }
    public ReportReasonTemplate? ReportReasonTemplate { get; set; }

    // Mô tả thêm / lý do khác
    public string? Data { get; set; }

    public DateTime CreatedAt { get; set; }
}
