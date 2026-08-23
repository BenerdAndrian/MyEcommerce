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
    [Authorize(Roles = "Customer")]
    [HttpPut("{paymentId}/{paymentMethodId}")]
    public async Task<IActionResult> UpdateOrderPayment(int paymentId, int paymentMethodId)
    {
        await _PaymentService.UpdateOrderPaymentMethod(paymentId,paymentMethodId);
        return Ok();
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
    public async Task<IActionResult> UpdatePaymentMethodStatus(int paymentId)
    {
        await _PaymentService.GetAllPaymentTransactionByPaymentId(paymentId);
        return Ok();
    }

    //khi user bấm order, fe sẽ gọi api tạo order + gọi api tạo payment là api này(gọi 2 api)
    //Tạo paymentUrl để redirect client đến trang thanh toán của provider: nó nói là tôi muốn thanh toán order này
    // [HttpPost("{paymentId}/checkout")]

    // public async Task<IActionResult> CreateMockPaymentUrl(int paymentId)
    // {
    //     var paymentCreationResult = await _PaymentService.InitiatePaymentAsync(paymentId);
    //     //fe nhận result này chứa transactionId và url trang thanh toán, fe direct tới url này
    //     return Ok(paymentCreationResult);
    // }


    //api giả lập provider gửi data về khi user thanh toán success hay fail, api này do backend cung cấp cùng với khi gửi payment url
    // [HttpPost("callback/mock")]
    // public async Task<IActionResult> MockCallback(
    // MockPaymentCallbackRequest request)
    // {
    //     await _PaymentService.HandleCallbackAsync(request);

    //     return Ok();
    // }


}