public class ReportReasonTemplateResponseDto
{
    public int ReportReasonTemplateId { get; set; }

    public int ReportTargetId { get; set; }
    
    public string ReportTargetName{set;get;}=null!;

    public string ReportTitle { get; set; } = null!;

    public string Message { get; set; } = null!;
}