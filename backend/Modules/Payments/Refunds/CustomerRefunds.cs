using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Khách xem các khoản hoàn tiền của đơn mình (chỉ đọc): số tiền, lý do, trạng thái, mốc thời gian.
// Không lộ dữ liệu nội bộ (mã tham chiếu cổng, ghi chú, người duyệt). Khoản đã hủy (ghi nhận nhầm) không hiện.
public class CustomerRefundDto
{
    public int RefundId { get; set; }
    public int? AfterSaleId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "";
    public PaymentRefundReason Reason { get; set; }
    public PaymentRefundStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

[ApiController]
[Authorize]
public class CustomerRefundController(IPaymentRefundService refunds) : ControllerBase
{
    [HttpGet("api/Order/me/{orderId:int}/refunds")]
    public async Task<IActionResult> GetForMyOrder(int orderId) => Ok(await refunds.GetForMyOrderAsync(orderId));
}
