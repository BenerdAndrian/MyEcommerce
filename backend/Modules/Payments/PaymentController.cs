using System.Security.Claims;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
//get api/Payment (admin)
//put api/payment/paymentID


public class PaymentController : ControllerBase
{
    private readonly IPaymentService _PaymentService;

    public PaymentController(IPaymentService PaymentService)
    {
        _PaymentService = PaymentService;
    }

    // Phân trang (s15t): { items, totalItems, currentPage, pageSize, totalPages }; lọc status / paymentMethodId / orderId / from / to
    [Authorize(Roles = "Admin")]
    [HttpGet]
    [ProducesResponseType<PagedResult<PaymentResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPaymentsAsync([FromQuery] PaymentQueryDto request)
    {
        return Ok(await _PaymentService.GetPaymentsAsync(request));
    }

    // s15t: mọi phương thức thanh toán kể cả đang tắt (bật / tắt bằng PATCH {id}/active | deactive)
    [Authorize(Roles = "Admin")]
    [HttpGet("methods")]
    [ProducesResponseType<List<PaymentMethodAdminDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPaymentMethodsAsync()
    {
        return Ok(await _PaymentService.GetPaymentMethodsAsync());
    }
    [Authorize(Roles = "Admin")]
    [HttpPatch("{paymentMethodId}/active")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePaymentMethodStatusActive(int paymentMethodId)
    {
        await _PaymentService.SwitchPaymentMethodStatusActive(paymentMethodId);
        return Ok();
    }
    [Authorize(Roles = "Admin")]
     [HttpPatch("{paymentMethodId}/deactive")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePaymentMethodStatusDeActive(int paymentMethodId)
    {
        await _PaymentService.SwitchPaymentMethodStatusDeActive(paymentMethodId);
        return Ok();
    }
    [Authorize(Roles = "Admin")]
     [HttpGet("{paymentId}/transactions")]
    [ProducesResponseType<List<PaymentTransactionResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPaymentTransactions(int paymentId)
    {
        // s15m: trước đây bỏ kết quả và trả 200 rỗng
        return Ok(await _PaymentService.GetAllPaymentTransactionByPaymentId(paymentId));
    }
}
