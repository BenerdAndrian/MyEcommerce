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

    public OrderController(IPaymentService PaymentService)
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

    [HttpPut("{paymentId}/method")]
    public async Task<IActionResult> UpdateOrderPayment(int paymentId)
    {
        await _PaymentService.UpdateOrderPayment();
        return Ok();
    }
    //khi user bấm order, fe sẽ gọi api tạo order + gọi api tạo payment là api này(gọi 2 api)
    //Tạo paymentUrl để redirect client đến trang thanh toán của provider: nó nói là tôi muốn thanh toán order này
    [HttpPost("{paymentId}/checkout")]

    public async Task<IActionResult> CreateMockPaymentUrl(int paymentId)
    {
        var paymentCreationResult = await _PaymentService.InitiatePaymentAsync(paymentId);
        //fe nhận result này chứa transactionId và url trang thanh toán, fe direct tới url này
        return Ok(paymentCreationResult);
    }


    //api giả lập provider gửi data về khi user thanh toán success hay fail, api này do backend cung cấp cùng với khi gửi payment url
    [HttpPost("callback/mock")]
    public async Task<IActionResult> MockCallback(
    MockPaymentCallbackRequest request)
    {
        await _PaymentService.HandleCallbackAsync(request);

        return Ok();
    }


}