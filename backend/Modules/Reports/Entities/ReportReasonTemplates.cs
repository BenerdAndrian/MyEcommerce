using System.ComponentModel.DataAnnotations.Schema;

[Table("ReportReasonTemplates")]
public class ReportReasonTemplate
{
    public int ReportReasonTemplateId { get; set; }

    public int ReportTargetId { get; set; }
    public ReportTarget ReportTarget { get; set; } = null!;

    public string ReportTitle { get; set; } = null!;

    public string Message { get; set; } = null!;
}