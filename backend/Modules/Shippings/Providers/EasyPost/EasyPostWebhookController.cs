using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// Nhận webhook tracker của EasyPost (tracker.created / tracker.updated).
// Chỉ tin event có chữ ký HMAC hợp lệ (header X-Hmac-Signature, secret
// "EasyPost:WebhookSecret" lấy từ configuration/user-secrets).
[ApiController]
[Route("api/webhooks/easypost")]
public class EasyPostWebhookController : ControllerBase
{
    private const string SignatureHeader = "X-Hmac-Signature";
    private const string SignaturePrefix = "hmac-sha256-hex=";

    private readonly IShipmentTrackingService _shipmentTrackingService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<EasyPostWebhookController> _logger;

    public EasyPostWebhookController(
        IShipmentTrackingService shipmentTrackingService,
        IConfiguration configuration,
        ILogger<EasyPostWebhookController> logger)
    {
        _shipmentTrackingService = shipmentTrackingService;
        _configuration = configuration;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ReceiveAsync(CancellationToken cancellationToken)
    {
        var secret = _configuration["EasyPost:WebhookSecret"];

        if (string.IsNullOrWhiteSpace(secret))
        {
            // Chưa cấu hình secret thì không xử lý webhook nào
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        using var memory = new MemoryStream();
        await Request.Body.CopyToAsync(memory, cancellationToken);
        var body = memory.ToArray();

        if (!IsValidSignature(body, Request.Headers[SignatureHeader].ToString(), secret))
        {
            return Unauthorized();
        }

        CarrierTrackingUpdate? update;

        try
        {
            update = ParseTrackerEvent(body);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // Chữ ký đúng nhưng nội dung không đọc được: 400 (trước s15h ném 500 → EasyPost gửi lại mãi)
            _logger.LogWarning("EasyPost webhook: payload không hợp lệ ({Error}).", ex.GetType().Name);
            return BadRequest();
        }

        // Event không phải tracker hoặc trạng thái không cần xử lý: trả 200 để EasyPost không gửi lại
        if (update == null)
            return Ok();

        var applied =
            await _shipmentTrackingService.ApplyCarrierTrackingUpdateAsync(
                update,
                cancellationToken);

        if (!applied)
        {
            _logger.LogInformation(
                "EasyPost tracking {TrackingCode} ({Status}) không áp dụng (không tìm thấy parcel hoặc trạng thái cũ).",
                update.TrackingCode,
                update.Status);
        }

        return Ok();
    }

    internal static bool IsValidSignature(byte[] body, string header, string secret)
    {
        if (string.IsNullOrWhiteSpace(header) ||
            !header.StartsWith(SignaturePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var key = Encoding.UTF8.GetBytes(secret.Normalize(NormalizationForm.FormKD));
        var expected = Convert.ToHexString(HMACSHA256.HashData(key, body)).ToLowerInvariant();
        var actual = header[SignaturePrefix.Length..].Trim().ToLowerInvariant();

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(actual));
    }

    internal static CarrierTrackingUpdate? ParseTrackerEvent(byte[] body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        var description = root.TryGetProperty("description", out var d) ? d.GetString() : null;

        if (description is not ("tracker.created" or "tracker.updated") ||
            !root.TryGetProperty("result", out var result))
        {
            return null;
        }

        var trackingCode = result.TryGetProperty("tracking_code", out var t) ? t.GetString() : null;
        var carrierStatus = result.TryGetProperty("status", out var s) ? s.GetString() : null;

        var status = MapEasyPostStatus(carrierStatus);

        if (string.IsNullOrWhiteSpace(trackingCode) || status == null)
            return null;

        // Lấy message/thời điểm của tracking detail mới nhất nếu có
        string? message = null;
        var occurredAt = DateTime.UtcNow;

        if (result.TryGetProperty("tracking_details", out var details) &&
            details.ValueKind == JsonValueKind.Array &&
            details.GetArrayLength() > 0)
        {
            var latest = details[details.GetArrayLength() - 1];

            message = latest.TryGetProperty("message", out var m) ? m.GetString() : null;

            if (latest.TryGetProperty("datetime", out var dt) &&
                DateTime.TryParse(dt.GetString(), CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
            {
                occurredAt = parsed;
            }
        }

        return new CarrierTrackingUpdate
        {
            TrackingCode = trackingCode,
            Status = status.Value,
            Description = message ?? carrierStatus,
            OccurredAt = occurredAt
        };
    }

    // Trạng thái tracker của EasyPost -> ShipmentStatus nội bộ
    private static ShipmentStatus? MapEasyPostStatus(string? status)
    {
        return status switch
        {
            "pre_transit" => ShipmentStatus.PickUpScheduled,
            "in_transit" => ShipmentStatus.InTransit,
            "out_for_delivery" or "available_for_pickup" => ShipmentStatus.OutForDelivery,
            "delivered" => ShipmentStatus.Delivered,
            "failure" => ShipmentStatus.DeliveryFailed,
            "return_to_sender" => ShipmentStatus.Returned,
            "cancelled" => ShipmentStatus.Cancelled,
            _ => null
        };
    }
}
