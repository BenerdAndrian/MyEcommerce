using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

// Refund ledger. Luồng qua API cổng: Pending → approve → submit → (Completed | ProviderAccepted → reconcile |
// Failed). Luồng thủ công vẫn còn: approve → (admin hoàn ở cổng merchant) → complete kèm mã tham chiếu.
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
    [ProducesResponseType<List<PaymentRefundDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(
        [FromQuery] PaymentRefundStatus? status,
        [FromQuery] int take = 50,
        [FromQuery] int? orderId = null,
        [FromQuery] int? afterSaleId = null)
    {
        return Ok(await _paymentRefundService.GetAsync(status, take, orderId, afterSaleId));
    }

    // Lịch sử sự kiện (audit/đối soát)
    [HttpGet("{refundId:int}/events")]
    [ProducesResponseType<List<PaymentRefundEventDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetEvents(int refundId)
    {
        return Ok(await _paymentRefundService.GetEventsAsync(refundId));
    }

    // Admin nhập tài khoản nhận hoàn (khách báo qua điện thoại / chat) cho khoản phải chuyển khoản
    [HttpPut("{refundId:int}/recipient")]
    [ProducesResponseType<PaymentRefundDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetRecipient(int refundId, [FromBody] RefundRecipientRequest request, CancellationToken cancellationToken) =>
        Ok(await _paymentRefundService.SetRecipientByAdminAsync(refundId,
            RefundRecipientRules.Normalize(request.BankName, request.AccountNumber, request.AccountName), cancellationToken));

    [HttpPost("{refundId:int}/approve")]
    [ProducesResponseType<PaymentRefundDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Approve(
        int refundId,
        [FromBody] PaymentRefundNoteDto? dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _paymentRefundService.ApproveAsync(refundId, dto?.Note, cancellationToken));
    }

    // Tiền đã hoàn ở cổng merchant/provider: ghi mã tham chiếu, chốt Completed
    [HttpPost("{refundId:int}/complete")]
    [ProducesResponseType<PaymentRefundDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Complete(
        int refundId,
        [FromBody] CompletePaymentRefundDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _paymentRefundService.CompleteAsync(refundId, dto, cancellationToken));
    }

    // Gửi đúng 1 lệnh hoàn qua API cổng (VNPay) cho nghĩa vụ đã duyệt. Kết quả chưa rõ → giữ
    // SubmittedToProvider và đối soát (worker / reconcile), không bao giờ tự gửi lại.
    [HttpPost("{refundId:int}/submit")]
    [EnableRateLimiting(RateLimitPolicies.ProviderAction)]
    [ProducesResponseType<PaymentRefundDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Submit(int refundId, CancellationToken cancellationToken)
    {
        return Ok(await _paymentRefundService.SubmitToProviderAsync(refundId, cancellationToken));
    }

    // Hỏi cổng kết quả lệnh hoàn đã gửi (chỉ đọc)
    [HttpPost("{refundId:int}/reconcile")]
    [EnableRateLimiting(RateLimitPolicies.ProviderAction)]
    [ProducesResponseType<PaymentRefundDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reconcile(int refundId, CancellationToken cancellationToken)
    {
        return Ok(await _paymentRefundService.ReconcileWithProviderAsync(refundId, cancellationToken));
    }

    // Hủy nghĩa vụ ghi nhầm (chỉ trước khi gửi provider)
    [HttpPost("{refundId:int}/cancel")]
    [ProducesResponseType<PaymentRefundDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel(
        int refundId,
        [FromBody] PaymentRefundNoteDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _paymentRefundService.CancelAsync(refundId, dto.Note, cancellationToken));
    }
}
