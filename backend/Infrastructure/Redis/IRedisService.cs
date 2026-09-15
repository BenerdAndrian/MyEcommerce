namespace InteractHub.Api.Infrastructure.Redis;
public interface IRedisService
{
    Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? expiry = null);

    Task<T?> GetAsync<T>(string key);

    Task<bool> ExistsAsync(string key);

    Task DeleteAsync(string key);

    Task<bool> ExpireAsync(
        string key,
        TimeSpan expiry);
}
