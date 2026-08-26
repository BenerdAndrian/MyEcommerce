//GET /api/reports?status=Pending&ReportTargetId=1&sortBy=CreatedAt&descending=true&search=abc&page=1&pageSize=20
using System.ComponentModel.DataAnnotations;

public class QueryReportDto
{
    // =========================
    // FILTER
    // =========================

    public ReportStatus? Status { get; set; }

    [Range(1, int.MaxValue)]
    public int? ReportTargetId { get; set; }

    [Range(1, int.MaxValue)]
    public int? ReportReasonTemplateId { get; set; }


    // =========================
    // SEARCH
    // =========================

    [MaxLength(100)]
    public string? Search { get; set; }


    // =========================
    // SORT
    // =========================

    [MaxLength(50)]
    public string? SortBy { get; set; }

    public bool Descending { get; set; }


    // =========================
    // PAGINATION
    // =========================

    [Range(1, int.MaxValue)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 20;
}