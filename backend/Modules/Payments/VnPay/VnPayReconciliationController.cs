using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Đơn VNPay quá hạn thanh toán mà QueryDR chưa xác định được (policy 19): admin xem lý do, số lần thử,
// và chạy lại đối soát ngay. Không có thao tác "hủy bất chấp": đơn chỉ bị hủy khi VNPay xác nhận chưa
// thanh toán (cùng luật với worker). Kiểm tra thêm trên cổng merchant VNPay nếu cần.
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/payments/vnpay/reconciliation")]
public class VnPayReconciliationController : ControllerBase
{
    private readonly IVnPayService _vnPayService;
    private readonly IOrderService _orderService;

    public VnPayReconciliationController(IVnPayService vnPayService, IOrderService orderService)
    {
        _vnPayService = vnPayService;
        _orderService = orderService;
    }

    // reviewOnly = chỉ đơn đã vượt ngưỡng số lần thử (Orders:UnpaidOnline:ReconcileReviewAfterAttempts)
    [HttpGet]
    public async Task<IActionResult> GetQueueAsync([FromQuery] bool reviewOnly, CancellationToken cancellationToken)
    {
        return Ok(await _vnPayService.GetReconciliationQueueAsync(reviewOnly, cancellationToken));
    }

    // Chạy lại QueryDR + hủy theo luật quá hạn cho 1 đơn: đã trả → ghi nhận; chưa trả → hủy; chưa rõ → giữ nguyên
    [HttpPost("{orderId:int}")]
    public async Task<IActionResult> ReconcileNowAsync(int orderId, CancellationToken cancellationToken)
    {
        var cancelled = await _orderService.ExpireUnpaidOrderAsync(orderId, cancellationToken);
        var queue = await _vnPayService.GetReconciliationQueueAsync(false, cancellationToken);

        return Ok(new
        {
            OrderId = orderId,
            Cancelled = cancelled,
            Unresolved = queue.FirstOrDefault(x => x.OrderId == orderId)
        });
    }
}
