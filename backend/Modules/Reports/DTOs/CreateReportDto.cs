public class CreateReportDto
{
     public int? ReportReasonTemplateId { get; set; }
     public int TargetId{set;get;}
     //thông tin bổ sung thêm("sản phẩm này mua nhiều lần rồi giờ mới lỗi")
     public string? Data{set;get;}
}