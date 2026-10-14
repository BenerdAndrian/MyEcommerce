using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Sổ nghĩa vụ hoàn tiền (chưa tự gọi API hoàn tiền của provider)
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

    // Admin đã hoàn ở cổng merchant: ghi mã tham chiếu, chốt Refunded
    [HttpPost("{refundId:int}/complete")]
    public async Task<IActionResult> Complete(
        int refundId,
        [FromBody] CompletePaymentRefundDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _paymentRefundService.CompleteAsync(refundId, dto, cancellationToken));
    }
}
