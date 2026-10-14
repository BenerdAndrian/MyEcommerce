using System.Text.Json;
using Application.Common.Geocoding;
using InteractHub.Api.Infrastructure.Redis;
using StackExchange.Redis;

namespace Infrastructure.Geocoding.Preview;

public sealed class GeocodingPreviewData
{
    public Guid Token { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public GeoCodingProvider? Provider { get; set; }
    public GeocodingConfidence? Confidence { get; set; }
    public GeocodingAccuracy? Accuracy { get; set; }
    // Tọa độ provider trả về đủ tin cậy (không cần user chọn lại trên map)
    public bool IsReliable { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}



public sealed class RedisGeocodingPreviewStore : IGeocodingPreviewStore
{
    private const string Prefix = "geocoding-preview:";

    private readonly IRedisService _redisService;

    public RedisGeocodingPreviewStore(
        IRedisService redis)
    {
        _redisService = redis;
    }

    public async Task<Guid> CreateAsync(
    GeoLocation? location,
    TimeSpan expiry,
    CancellationToken cancellationToken = default)
{
    var token = Guid.NewGuid();

    var data = new GeocodingPreviewData
    {
        Token = token,
        Latitude = location?.Latitude,
        Longitude = location?.Longitude,
        Provider = location?.Provider,
        Confidence = location?.Confidence,
        Accuracy = location?.Accuracy,
        IsReliable = location?.IsReliable ?? false,
        CreatedAtUtc = DateTime.UtcNow
    };

    var key = $"{Prefix}{token}";

    await _redisService.SetAsync(
        key,
        data,
        expiry);

    return token;
}

 public async Task<GeocodingPreviewData?> GetAsync(
        Guid token,
        CancellationToken cancellationToken = default)
    {
        var key = $"{Prefix}{token}";

        return await _redisService
            .GetAsync<GeocodingPreviewData>(key);
    }

    public async Task DeleteAsync(
        Guid token,
        CancellationToken cancellationToken = default)
    {
        var key = $"{Prefix}{token}";

        await _redisService.DeleteAsync(key);
    }
}
