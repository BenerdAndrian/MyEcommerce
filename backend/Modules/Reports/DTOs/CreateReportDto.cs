using System.ComponentModel.DataAnnotations;

public class CreateReportDto
{
    [Required]
    public ReportTargetType TargetType { get; set; }

    [Range(1, int.MaxValue)]
    public int TargetId { get; set; }

    // Lý do có sẵn (GET api/report-reason-templates?targetId=1|2); không chọn thì phải ghi Data
    public int? ReportReasonTemplateId { get; set; }

    //thông tin bổ sung / lý do khác
    [StringLength(1000)]
    public string? Data { get; set; }
}
