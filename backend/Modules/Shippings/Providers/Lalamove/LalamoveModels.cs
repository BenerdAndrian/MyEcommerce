using System.Net;
using System.Text.Json.Serialization;

// Kiểu dữ liệu API Lalamove v3. Mọi request / response bọc trong "data". Số tiền và tọa độ là chuỗi.
public sealed class LalamoveEnvelope<T> where T : class
{
    [JsonPropertyName("data")] public T? Data { get; set; }
}

public sealed class LalamoveCity
{
    [JsonPropertyName("locode")] public string? Locode { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("services")] public List<LalamoveService> Services { get; set; } = [];
}

public sealed class LalamoveService
{
    [JsonPropertyName("key")] public string Key { get; set; } = string.Empty;
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("dimensions")] public LalamoveDimensions? Dimensions { get; set; }
    [JsonPropertyName("load")] public LalamoveMeasure? Load { get; set; }
}

public sealed class LalamoveDimensions
{
    [JsonPropertyName("length")] public LalamoveMeasure? Length { get; set; }
    [JsonPropertyName("width")] public LalamoveMeasure? Width { get; set; }
    [JsonPropertyName("height")] public LalamoveMeasure? Height { get; set; }
}

public sealed class LalamoveMeasure
{
    [JsonPropertyName("value")] public string? Value { get; set; }
    [JsonPropertyName("unit")] public string? Unit { get; set; }
}

public sealed class LalamoveCoordinates
{
    [JsonPropertyName("lat")] public string Lat { get; set; } = string.Empty;
    [JsonPropertyName("lng")] public string Lng { get; set; } = string.Empty;
}

public sealed class LalamoveStop
{
    [JsonPropertyName("stopId")] public string? StopId { get; set; }
    [JsonPropertyName("coordinates")] public LalamoveCoordinates? Coordinates { get; set; }
    [JsonPropertyName("address")] public string? Address { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("phone")] public string? Phone { get; set; }
    [JsonPropertyName("POD")] public LalamovePod? Pod { get; set; }
}

public sealed class LalamovePod
{
    // PENDING / DELIVERED / SIGNED / FAILED
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("deliveredAt")] public DateTime? DeliveredAt { get; set; }
    [JsonPropertyName("failedAt")] public DateTime? FailedAt { get; set; }
}

public sealed class LalamovePriceBreakdown
{
    [JsonPropertyName("total")] public string? Total { get; set; }
    [JsonPropertyName("currency")] public string? Currency { get; set; }
}

public sealed class LalamoveQuotation
{
    [JsonPropertyName("quotationId")] public string QuotationId { get; set; } = string.Empty;
    [JsonPropertyName("serviceType")] public string? ServiceType { get; set; }
    [JsonPropertyName("expiresAt")] public DateTime? ExpiresAt { get; set; }
    [JsonPropertyName("stops")] public List<LalamoveStop> Stops { get; set; } = [];
    [JsonPropertyName("priceBreakdown")] public LalamovePriceBreakdown? PriceBreakdown { get; set; }
}

public sealed class LalamoveOrder
{
    [JsonPropertyName("orderId")] public string OrderId { get; set; } = string.Empty;
    [JsonPropertyName("quotationId")] public string? QuotationId { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("shareLink")] public string? ShareLink { get; set; }
    [JsonPropertyName("driverId")] public string? DriverId { get; set; }
    [JsonPropertyName("priceBreakdown")] public LalamovePriceBreakdown? PriceBreakdown { get; set; }
    [JsonPropertyName("stops")] public List<LalamoveStop> Stops { get; set; } = [];
}

// Webhook (bản v3): apiKey, timestamp (giây), signature, eventId, eventType, eventVersion, data { order { orderId, status... },
// prevOrderId (ORDER_REPLACED), updatedAt }
public sealed class LalamoveWebhookEvent
{
    [JsonPropertyName("apiKey")] public string? ApiKey { get; set; }
    [JsonPropertyName("timestamp")] public long Timestamp { get; set; }
    [JsonPropertyName("signature")] public string? Signature { get; set; }
    [JsonPropertyName("eventId")] public string? EventId { get; set; }
    [JsonPropertyName("eventType")] public string? EventType { get; set; }
}

// Lỗi xác định từ Lalamove (4xx): mã lỗi ERR_* (có thể rỗng). Không chứa khóa / chữ ký.
public class LalamoveApiException(string code, int statusCode)
    : HttpRequestException($"Lalamove: {code}", null, (HttpStatusCode)statusCode)
{
    public string Code { get; } = code;

    public bool IsOutOfService => Code is "ERR_OUT_OF_SERVICE_AREA" or "ERR_INVALID_SERVICE_TYPE" or "ERR_REVERSE_GEOCODE_FAILURE";
    public bool IsNotFound => (int)(StatusCode ?? 0) == 404 || Code == "ERR_ORDER_NOT_FOUND";
}
