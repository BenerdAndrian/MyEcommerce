using System.Text.Json;
using StackExchange.Redis;

namespace InteractHub.Api.Infrastructure.Redis;

public class RedisService : IRedisService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly IDatabase _database;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public RedisService(IConnectionMultiplexer redis)
    {
        _redis = redis;
        _database = _redis.GetDatabase();
    }

    public async Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? expiry = null)
    {
        var json = JsonSerializer.Serialize(value, JsonOptions);

        if (expiry.HasValue)
        {
            await _database.StringSetAsync(key, json, expiry.Value);
            return;
        }

        await _database.StringSetAsync(key, json);
    }

    public async Task<T?> GetAsync<T>(string key)
    {
        var value = await _database.StringGetAsync(key);

        if (value.IsNullOrEmpty)
            return default;

        return JsonSerializer.Deserialize<T>(
            value.ToString(),
            JsonOptions);
    }

    public async Task<bool> ExistsAsync(string key)
    {
        return await _database.KeyExistsAsync(key);
    }

    public async Task DeleteAsync(string key)
    {
        await _database.KeyDeleteAsync(key);
    }

    public async Task<bool> ExpireAsync(
        string key,
        TimeSpan expiry)
    {
        return await _database.KeyExpireAsync(
            key,
            expiry);
    }
   
}
 public static class RedisKeys
{
    public static string ShipmentManagement(int shipmentId)
        => $"shipment-management:{shipmentId}";

    // Kết quả tính giỏ hàng (item đã chọn + promotion) của user
    public static string CartCalculation(int userId)
        => $"cart:calculation:{userId}";

    // Checkout session gắn với user để không đọc được session của người khác
    public static string CheckoutSession(int userId, Guid checkoutSessionId)
        => $"checkout:session:{userId}:{checkoutSessionId}";
        
//user đưa hàng trả về nơi sản xuất
    public static string logisticReturnShipmentData(int afterSaleId)
        => $"aftersale-management:{afterSaleId}-return";

    //dành cho exchange, gửi hàng exchange lại cho user
     public static string logisticDeliveryShipmentData(int afterSaleId)
        => $"aftersale-management:{afterSaleId}-Delivery";

    //lấy lại hàng về vì bị reject
    public static string logisticDeliveryShipmentDataForUser(int afterSaleId)
        => $"aftersale-management:{afterSaleId}-DeliveryBack";
}
