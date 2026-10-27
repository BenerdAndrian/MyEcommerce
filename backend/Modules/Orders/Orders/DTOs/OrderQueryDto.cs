using es;

// GET api/Order (Admin): lọc + phân trang (page mặc định 1, pageSize 20, tối đa 100).
// Search: số = mã đơn, chữ = tên/SĐT người nhận. SortBy: CreatedAt (mặc định, mới nhất trước) | TotalAmount.
public class OrderQueryDto : BaseQueryDto
{
    public OrderFulfillmentStatus? Status { get; set; }
    public PaymentStatus? PaymentStatus { get; set; }
    public int? UserId { get; set; }
    // POS: lọc theo kênh bán / cửa hàng
    public SalesChannel? SalesChannel { get; set; }
    public int? StoreId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}
