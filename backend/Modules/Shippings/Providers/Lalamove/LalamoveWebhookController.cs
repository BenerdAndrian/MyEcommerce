using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

// Webhook Lalamove v3 (tài liệu "Tutorial on Lalamove Webhook", 04/2026). Xác thực:
//  1. apiKey trong body = khóa của mình; 2. chữ ký HMAC (LalamoveSignature) trên path URL webhook + JSON của "data";
//  3. KHÔNG tin trạng thái trong payload: đọc lại đơn qua API rồi mới áp (webhook có thể tới sai thứ tự, gửi lại tới 10 lần / 24 giờ).
// Trả lời: 200 = xong (cả body rỗng: Lalamove thử kết nối khi đăng ký URL); 401 = không phải Lalamove; 503 = chưa xác minh được, gửi lại.
// Lalamove khóa URL sau 10 lần thất bại liên tiếp → mọi sự kiện không xử lý vẫn trả 200.
[ApiController]
[Route("api/webhooks/lalamove")]
public class LalamoveWebhookController(
    IShipmentTrackingService tracking,
    ICarrierTrackingCodes trackingCodes,
    LalamoveProvider lalamove,
    IOptions<LalamoveOptions> options,
    ILogger<LalamoveWebhookController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [AllowAnonymous]
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ReceiveAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        string text;
        using (var reader = new StreamReader(Request.Body))
            text = await reader.ReadToEndAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(text))
            return Ok();

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            logger.LogWarning("Lalamove webhook: body không phải JSON, bỏ qua.");
            return Ok();
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("data", out var data))
                return Ok();

            var payload = root.Deserialize<LalamoveWebhookEvent>();
            if (payload == null || !IsSigned(payload, data, Request.PathBase.Add(Request.Path).Value ?? string.Empty))
            {
                logger.LogWarning("Lalamove webhook: sai apiKey hoặc chữ ký.");
                return Unauthorized();
            }

            var orderId = OrderId(data);
            logger.LogInformation("Lalamove webhook: {EventType} {EventId}.", payload.EventType, payload.EventId);

            try
            {
                switch (payload.EventType)
                {
                    case "ORDER_REPLACED":
                        // CS hủy đơn cũ, tạo đơn mới cùng hàng: kiện theo mã mới rồi đọc trạng thái đơn mới
                        if (orderId != null && data.TryGetProperty("prevOrderId", out var prev) && prev.GetString() is { Length: > 0 } prevOrderId)
                            await trackingCodes.ReplaceAsync(prevOrderId, orderId, cancellationToken);
                        await ApplyCurrentStatusAsync(orderId, cancellationToken);
                        break;
                    case "ORDER_STATUS_CHANGED" or "POD_STATUS_CHANGED" or "DRIVER_ASSIGNED" or "ORDER_EDITED":
                        await ApplyCurrentStatusAsync(orderId, cancellationToken);
                        break;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                logger.LogWarning("Lalamove webhook: chưa đọc lại được đơn ({Error}), chờ gửi lại.", ex.GetType().Name);
                return StatusCode(StatusCodes.Status503ServiceUnavailable);
            }

            return Ok();
        }
    }

    private async Task ApplyCurrentStatusAsync(string? orderId, CancellationToken cancellationToken)
    {
        if (orderId == null)
            return;
        var order = await lalamove.GetOrderAsync(orderId, cancellationToken);
        if (order != null && LalamoveStatusMapper.Map(order) is { } status)
            await tracking.ApplyCarrierTrackingUpdateAsync(LalamoveStatusMapper.ToUpdate(orderId, order, status, null), cancellationToken);
    }

    // Chữ ký tính trên JSON gọn của "data" (JSON.stringify phía Lalamove): thử nguyên văn trước, rồi bản gọn lại
    internal bool IsSigned(LalamoveWebhookEvent payload, JsonElement data, string path)
    {
        var key = options.Value.ApiKey;
        if (string.IsNullOrEmpty(payload.ApiKey) || !LalamoveSignature.Matches(key.ToLowerInvariant(), payload.ApiKey.ToLowerInvariant()))
            return false;

        foreach (var body in new[] { data.GetRawText(), JsonSerializer.Serialize(data, Compact) }.Distinct())
        {
            var expected = LalamoveSignature.Sign(options.Value.ApiSecret, payload.Timestamp, "POST", path, body);
            if (LalamoveSignature.Matches(expected, payload.Signature))
                return true;
        }
        return false;
    }

    private static string? OrderId(JsonElement data) =>
        data.TryGetProperty("order", out var order) && order.ValueKind == JsonValueKind.Object &&
        order.TryGetProperty("orderId", out var id) && id.ValueKind == JsonValueKind.String
            ? id.GetString()
            : null;
}
