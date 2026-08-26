using System.ComponentModel.DataAnnotations.Schema;

[Table("Reports")]
public class Report
{
    public int ReportId { get; set; }
   
    // Lý do có sẵn mà user chọn
    public int? ReportReasonTemplateId { get; set; }
    public ReportReasonTemplate? ReportReasonTemplate { get; set; }

    // 2 : product2/user2/order2...
    public int TargetId { get; set; }

    public ReportStatus ReportStatus { get; set; }
     public DateTime CreatedAt { get; set; }
    public ICollection<UserReport> UserReports { get; set; }
        = new List<UserReport>();
}