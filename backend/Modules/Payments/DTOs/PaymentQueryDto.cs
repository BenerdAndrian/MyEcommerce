using es;

// s15t (user duyệt 2026-10-23): GET api/Payment (Admin) lọc + phân trang (trang 1, 20 / trang, tối đa 100).
// Search số = mã payment hoặc mã đơn. SortBy: CreatedAt | Amount | PaidAt (+ Descending);
// không có / sai SortBy → mới nhất trước (mã payment giảm dần).
public class PaymentQueryDto : BaseQueryDto
{
    public PaymentStatus? Status { get; set; }
    public int? PaymentMethodId { get; set; }
    public int? OrderId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

// s15t: GET api/Payment/methods (Admin) — mọi phương thức, kể cả đang tắt (checkout chỉ thấy phương thức đang bật)
public class PaymentMethodAdminDto
{
    public int PaymentMethodId { get; set; }
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public PaymentMethodType Type { get; set; }
    public bool IsActive { get; set; }
}
