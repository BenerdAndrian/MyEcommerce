using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Payment online quá hạn / khoản thu after-sale mà truy vấn cổng chưa xác định được (policy 19): admin xem lý do, số lần thử,
// và chạy lại đối soát ngay. Không có thao tác "hủy bất chấp": đơn chỉ bị hủy khi VNPay xác nhận chưa
// thanh toán (cùng luật với worker). Kiểm tra thêm trên cổng merchant VNPay nếu cần.
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/payments/reconciliation")]
// Route cũ (trước khi tách provider) giữ để tương thích
[Route("api/admin/payments/vnpay/reconciliation")]
public class PaymentReconciliationController : ControllerBase
{
    private readonly IOnlinePaymentService _payments;
    private readonly IOrderService _orderService;

    public PaymentReconciliationController(IOnlinePaymentService payments, IOrderService orderService)
    {
        _payments = payments;
        _orderService = orderService;
    }

    // reviewOnly = chỉ đơn đã vượt ngưỡng số lần thử (Orders:UnpaidOnline:ReconcileReviewAfterAttempts)
    [HttpGet]
    public async Task<IActionResult> GetQueueAsync([FromQuery] bool reviewOnly, CancellationToken cancellationToken)
    {
        return Ok(await _payments.GetReconciliationQueueAsync(reviewOnly, cancellationToken));
    }

    // Khoản thu after-sale: chạy QueryDR ngay (đã trả → ghi nhận; chưa trả → đóng giao dịch; chưa rõ → giữ)
    [HttpPost("after-sale-payments/{paymentId:int}")]
    public async Task<IActionResult> ReconcileAfterSalePaymentAsync(int paymentId, CancellationToken cancellationToken)
    {
        var result = await _payments.ReconcileAfterSalePaymentAsync(paymentId, DateTime.UtcNow, cancellationToken);
        return Ok(new { PaymentId = paymentId, Outcome = result.Outcome.ToString(), result.Reason });
    }

    // Chạy lại QueryDR + hủy theo luật quá hạn cho 1 đơn: đã trả → ghi nhận; chưa trả → hủy; chưa rõ → giữ nguyên
    [HttpPost("{orderId:int}")]
    public async Task<IActionResult> ReconcileNowAsync(int orderId, CancellationToken cancellationToken)
    {
        var cancelled = await _orderService.ExpireUnpaidOrderAsync(orderId, cancellationToken);
        var queue = await _payments.GetReconciliationQueueAsync(false, cancellationToken);

        return Ok(new
        {
            OrderId = orderId,
            Cancelled = cancelled,
            Unresolved = queue.FirstOrDefault(x => x.OrderId == orderId)
        });
    }
}
