using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

// Webhook trạng thái đơn của GHN (tài liệu "Order Status Callback", 2026-10-14). GHN KHÔNG ký payload;
// xác thực bằng:
//  1. Custom header bí mật cấu hình ở GHN Developer Portal (GHN:WebhookHeaderName / GHN:WebhookToken).
//  2. ShopID trong payload phải là shop của hệ thống (GHN:ShopId hoặc mã shop của một kho).
//  3. Không tin trạng thái trong payload: đọc lại trạng thái từ GHN Order Info API rồi mới áp dụng.
// Trả lời: 2xx = xong; 4xx = GHN bỏ (không retry); 5xx = GHN retry. Trùng/sai thứ tự xử lý bởi
// ApplyCarrierTrackingUpdateAsync (parcel chỉ đi tới). Staging: header bí mật là cơ chế duy nhất GHN cho.
[ApiController]
[Route("api/webhooks/ghn")]
public class GhnWebhookController : ControllerBase
{
    private readonly IShipmentTrackingService _shipmentTrackingService;
    private readonly GhnProvider _ghnProvider;
    private readonly ICarrierShopAccounts _shops;
    private readonly GhnOptions _options;
    private readonly ILogger<GhnWebhookController> _logger;

    public GhnWebhookController(
        IShipmentTrackingService shipmentTrackingService,
        GhnProvider ghnProvider,
        ICarrierShopAccounts shops,
        IOptions<GhnOptions> options,
        ILogger<GhnWebhookController> logger)
    {
        _shipmentTrackingService = shipmentTrackingService;
        _ghnProvider = ghnProvider;
        _shops = shops;
        _options = options.Value;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ReceiveAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.WebhookToken) || !_options.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        if (!TokenMatches(Request.Headers[_options.WebhookHeaderName].ToString(), _options.WebhookToken))
            return Unauthorized();

        GhnWebhookPayload? payload;

        try
        {
            payload = await JsonSerializer.DeserializeAsync<GhnWebhookPayload>(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return BadRequest();
        }

        if (payload == null || string.IsNullOrWhiteSpace(payload.OrderCode))
            return BadRequest();

        // Đã qua xác thực header: ghi vết để đối soát vận hành (không log token/payload)
        _logger.LogInformation("GHN webhook: {Type} cho đơn {OrderCode}.", payload.Type, payload.OrderCode);

        // Chỉ sự kiện trạng thái; sự kiện khác (cân nặng, phí, COD...) chưa xử lý → 200 để GHN không gửi lại
        if (payload.Type is not ("switch_status" or "create"))
            return Ok();

        var shopId = payload.ShopId.ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (!await IsOwnShopAsync(shopId, cancellationToken))
        {
            _logger.LogWarning("GHN webhook: ShopID không thuộc hệ thống, bỏ qua đơn {OrderCode}.", payload.OrderCode);
            return Unauthorized();
        }

        GhnOrderDetail? detail;

        try
        {
            detail = await _ghnProvider.GetOrderDetailAsync(payload.OrderCode, shopId, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Không xác minh được lúc này: để GHN gửi lại
            _logger.LogWarning("GHN webhook: không xác minh được đơn {OrderCode} ({Error}).", payload.OrderCode, ex.GetType().Name);
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (detail?.Status == null)
            return Ok();

        var status = GhnStatusMapper.Map(detail.Status);

        if (status == null)
            return Ok();

        if (GhnStatusMapper.NeedsManualHandling(detail.Status))
        {
            _logger.LogWarning(
                "GHN: đơn {OrderCode} ở trạng thái {Status}, cần xử lý thủ công.",
                payload.OrderCode,
                detail.Status);
        }

        await _shipmentTrackingService.ApplyCarrierTrackingUpdateAsync(
            GhnStatusMapper.ToUpdate(payload.OrderCode, detail.Status, status.Value, detail.UpdatedDate ?? payload.Time),
            cancellationToken);

        return Ok();
    }

    private async Task<bool> IsOwnShopAsync(string shopId, CancellationToken cancellationToken) =>
        shopId == _options.ShopId || await _shops.IsWarehouseShopAsync(GhnProvider.Code, shopId, cancellationToken);

    internal static bool TokenMatches(string provided, string expected) =>
        !string.IsNullOrEmpty(provided) &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(expected));
}

public class GhnWebhookPayload
{
    [JsonPropertyName("ShopID")] public long ShopId { get; set; }
    [JsonPropertyName("OrderCode")] public string? OrderCode { get; set; }
    [JsonPropertyName("ClientOrderCode")] public string? ClientOrderCode { get; set; }
    [JsonPropertyName("Type")] public string? Type { get; set; }
    [JsonPropertyName("Status")] public string? Status { get; set; }
    [JsonPropertyName("Time")] public DateTime? Time { get; set; }
}
