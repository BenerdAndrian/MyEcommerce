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
    // Khoản phải chuyển khoản (đơn COD…) mà chưa có tài khoản nhận → khách nhập (PUT …/recipient)
    public bool NeedsBankAccount { get; set; }
    // Tài khoản nhận đã ghi: ngân hàng + 4 số cuối
    public string? RecipientMasked { get; set; }
}

public class RefundRecipientRequest
{
    public string BankName { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string AccountName { get; set; } = "";
}

[ApiController]
[Authorize]
public class CustomerRefundController(IPaymentRefundService refunds) : ControllerBase
{
    [HttpGet("api/Order/me/{orderId:int}/refunds")]
    [ProducesResponseType<List<CustomerRefundDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetForMyOrder(int orderId) => Ok(await refunds.GetForMyOrderAsync(orderId));

    // Khách nhập tài khoản nhận hoàn cho khoản phải chuyển khoản (đơn COD…)
    [HttpPut("api/Order/me/{orderId:int}/refunds/{refundId:int}/recipient")]
    public async Task<ActionResult<CustomerRefundDto>> SetRecipient(int orderId, int refundId, RefundRecipientRequest request, CancellationToken ct) =>
        Ok(await refunds.SetMyRecipientAsync(orderId, refundId,
            RefundRecipientRules.Normalize(request.BankName, request.AccountNumber, request.AccountName), ct));
}
