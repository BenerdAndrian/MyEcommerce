using System.ComponentModel.DataAnnotations.Schema;

// Lý do có sẵn khi khách báo cáo một loại đối tượng (bình luận, sản phẩm). Admin quản lý qua
// api/admin/report-reason-templates (s15k); mẫu đã được dùng thì chỉ tắt (IsActive), không xóa.
[Table("ReportReasonTemplates")]
public class ReportReasonTemplate : Entity
{
    public int ReportTargetId { get; set; }
    public ReportTarget ReportTarget { get; set; } = null!;

    public string ReportTitle { get; set; } = null!;

    public string Message { get; set; } = null!;

    // s15k: tắt = khách không thấy / không chọn được nữa; báo cáo cũ vẫn trỏ tới
    public bool IsActive { get; set; } = true;

    // s15k: thứ tự hiển thị cho khách (nhỏ trước)
    public int SortOrder { get; set; }
}
