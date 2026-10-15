using System.ComponentModel.DataAnnotations;

// Admin chấp nhận / từ chối report
public class ResolveReportDto
{
    [StringLength(1000)]
    public string? Note { get; set; }
}
