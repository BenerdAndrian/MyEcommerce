using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
    private readonly StoreDbContext _db;
    private readonly GhnOptions _options;
    private readonly ILogger<GhnWebhookController> _logger;

    public GhnWebhookController(
        IShipmentTrackingService shipmentTrackingService,
        GhnProvider ghnProvider,
        StoreDbContext db,
        IOptions<GhnOptions> options,
        ILogger<GhnWebhookController> logger)
    {
        _shipmentTrackingService = shipmentTrackingService;
        _ghnProvider = ghnProvider;
        _db = db;
        _options = options.Value;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpPost]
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
        shopId == _options.ShopId ||
        await _db.Set<WarehouseShippingProvider>().AnyAsync(x =>
            x.ShipmentProvider.ShipmentProviderCode == GhnProvider.Code &&
            x.ExternalShopId == shopId,
            cancellationToken);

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

// Trạng thái GHN (tài liệu "Order Status Codes") → trạng thái carrier nội bộ
public static class GhnStatusMapper
{
    // Cùng một cách ghi nhận cho webhook và đối soát định kỳ (TrackingReconcileService)
    public static CarrierTrackingUpdate ToUpdate(string orderCode, string ghnStatus, ShipmentStatus status, DateTime? occurredAt) => new()
    {
        TrackingCode = orderCode,
        Status = status,
        Description = $"GHN: {ghnStatus}",
        OccurredAt = (occurredAt ?? DateTime.UtcNow).ToUniversalTime()
    };

    public static ShipmentStatus? Map(string status) => status switch
    {
        "ready_to_pick" or "picking" or "money_collect_picking" => ShipmentStatus.PickUpScheduled,
        "picked" or "storing" or "sorting" or "transporting" => ShipmentStatus.InTransit,
        "delivering" or "money_collect_delivering" => ShipmentStatus.OutForDelivery,
        "delivered" => ShipmentStatus.Delivered,
        // Giao thất bại và đang hoàn về người gửi: chưa về tới kho
        "delivery_fail" or "waiting_to_return" or "return" or "return_transporting"
            or "return_sorting" or "returning" or "return_fail" => ShipmentStatus.DeliveryFailed,
        "returned" => ShipmentStatus.Returned,
        "cancel" => ShipmentStatus.Cancelled,
        // Sự cố cần người xử lý: không đổi parcel, ghi hành trình + báo Admin / kho (ShipmentTrackingService)
        "exception" or "lost" or "damage" or "scrap" => ShipmentStatus.Exception,
        _ => null
    };

    public static bool NeedsManualHandling(string status) =>
        status is "exception" or "lost" or "damage" or "scrap";
}
