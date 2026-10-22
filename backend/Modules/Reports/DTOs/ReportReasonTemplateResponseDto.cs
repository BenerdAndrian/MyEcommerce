using System.ComponentModel.DataAnnotations;

public class ReportReasonTemplateResponseDto
{
    public int ReportReasonTemplateId { get; set; }

    public int ReportTargetId { get; set; }

    public string ReportTargetName{set;get;}=null!;

    public string ReportTitle { get; set; } = null!;

    public string Message { get; set; } = null!;

    // s15k (Admin quản lý mẫu): khách chỉ nhận mẫu đang bật
    public bool IsActive { get; set; }

    public int SortOrder { get; set; }
}

// s15k: Admin tạo / sửa mẫu lý do báo cáo
public class SaveReportReasonTemplateDto
{
    // ReportTargetType: 1 Bình luận, 2 Sản phẩm
    public int ReportTargetId { get; set; }

    [Required, StringLength(200)]
    public string ReportTitle { get; set; } = null!;

    [Required, StringLength(1000)]
    public string Message { get; set; } = null!;

    [Range(0, 10_000)]
    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}
