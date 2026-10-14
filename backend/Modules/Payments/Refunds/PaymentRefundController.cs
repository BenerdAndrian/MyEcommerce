using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Refund ledger (chưa tự gọi API hoàn tiền của provider). Luồng thủ công:
// Pending → approve → (admin hoàn ở cổng merchant) → complete kèm mã tham chiếu → Completed.
// Approve KHÔNG phải hoàn thành công; chỉ complete (có mã tham chiếu) mới đổi trạng thái payment.
[ApiController]
[Route("api/admin/payment-refunds")]
[Authorize(Roles = "Admin")]
public class PaymentRefundController : ControllerBase
{
    private readonly IPaymentRefundService _paymentRefundService;

    public PaymentRefundController(IPaymentRefundService paymentRefundService)
    {
        _paymentRefundService = paymentRefundService;
    }

    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] PaymentRefundStatus? status,
        [FromQuery] int take = 50)
    {
        return Ok(await _paymentRefundService.GetAsync(status, take));
    }

    // Lịch sử sự kiện (audit/đối soát)
    [HttpGet("{refundId:int}/events")]
    public async Task<IActionResult> GetEvents(int refundId)
    {
        return Ok(await _paymentRefundService.GetEventsAsync(refundId));
    }

    [HttpPost("{refundId:int}/approve")]
    public async Task<IActionResult> Approve(
        int refundId,
        [FromBody] PaymentRefundNoteDto? dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _paymentRefundService.ApproveAsync(refundId, dto?.Note, cancellationToken));
    }

    // Tiền đã hoàn ở cổng merchant/provider: ghi mã tham chiếu, chốt Completed
    [HttpPost("{refundId:int}/complete")]
    public async Task<IActionResult> Complete(
        int refundId,
        [FromBody] CompletePaymentRefundDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _paymentRefundService.CompleteAsync(refundId, dto, cancellationToken));
    }

    [HttpPost("{refundId:int}/fail")]
    public async Task<IActionResult> Fail(
        int refundId,
        [FromBody] FailPaymentRefundDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _paymentRefundService.FailAsync(refundId, dto, cancellationToken));
    }

    // Hủy nghĩa vụ ghi nhầm (chỉ trước khi gửi provider)
    [HttpPost("{refundId:int}/cancel")]
    public async Task<IActionResult> Cancel(
        int refundId,
        [FromBody] PaymentRefundNoteDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _paymentRefundService.CancelAsync(refundId, dto.Note, cancellationToken));
    }
}
