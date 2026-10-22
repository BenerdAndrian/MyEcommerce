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

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public async Task<IActionResult> GetPaymentsAsync()
    {
        var payments = await _PaymentService.GetPaymentsAsync();
        return Ok(payments);
    }
    [Authorize(Roles = "Admin")]
    [HttpPatch("{paymentMethodId}/active")]
    public async Task<IActionResult> UpdatePaymentMethodStatusActive(int paymentMethodId)
    {
        await _PaymentService.SwitchPaymentMethodStatusActive(paymentMethodId);
        return Ok();
    }
    [Authorize(Roles = "Admin")]
     [HttpPatch("{paymentMethodId}/deactive")]
    public async Task<IActionResult> UpdatePaymentMethodStatusDeActive(int paymentMethodId)
    {
        await _PaymentService.SwitchPaymentMethodStatusDeActive(paymentMethodId);
        return Ok();
    }
    [Authorize(Roles = "Admin")]
     [HttpGet("{paymentId}/transactions")]
    public async Task<IActionResult> GetPaymentTransactions(int paymentId)
    {
        // s15m: trước đây bỏ kết quả và trả 200 rỗng
        return Ok(await _PaymentService.GetAllPaymentTransactionByPaymentId(paymentId));
    }
}
