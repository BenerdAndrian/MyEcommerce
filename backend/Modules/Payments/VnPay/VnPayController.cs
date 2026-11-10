using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/payments/vnpay")]
public class VnPayController : ControllerBase
{
    // VNPay đọc đúng tên RspCode/Message -> không camelCase
    private static readonly JsonSerializerOptions IpnJsonOptions = new()
    {
        PropertyNamingPolicy = null
    };

    private readonly IVnPayService _vnPayService;
    private readonly IOnlinePaymentService _onlinePayments;

    public VnPayController(IVnPayService vnPayService, IOnlinePaymentService onlinePayments)
    {
        _vnPayService = vnPayService;
        _onlinePayments = onlinePayments;
    }

    // Tạo lại URL thanh toán cho đơn VNPay chưa thanh toán
    [Authorize(Roles = "Customer")]
    [HttpPost("{orderId:int}/payment-url")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.PaymentLink)]
    [ProducesResponseType<PaymentUrlDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreatePaymentUrlAsync(int orderId)
    {
        var url = await _onlinePayments.CreatePaymentUrlAsync(
            orderId,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty);

        return Ok(new PaymentUrlDto(url));
    }

    // IPN server-to-server (cấu hình URL này trong merchant VNPay)
    [AllowAnonymous]
    [HttpGet("ipn")]
    // Chỉ VNPay gọi (JSON RspCode/Message giữ PascalCase): không đưa vào hợp đồng frontend
    [ApiExplorerSettings(IgnoreApi = true)]
    [ProducesResponseType<VnPayIpnResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> IpnAsync()
    {
        var result = await _vnPayService.HandleIpnAsync(ToPairs());

        return new JsonResult(result, IpnJsonOptions);
    }

    // Trình duyệt quay về: chỉ trả trạng thái hiện tại trong DB
    [AllowAnonymous]
    [HttpGet("return")]
    [ProducesResponseType<VnPayReturnResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReturnAsync()
    {
        return Ok(await _vnPayService.GetReturnStatusAsync(ToPairs()));
    }

    private List<KeyValuePair<string, string>> ToPairs()
    {
        return Request.Query
            .Select(x => new KeyValuePair<string, string>(x.Key, x.Value.ToString()))
            .ToList();
    }
}
