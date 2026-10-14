public interface IShippingSystemConfigRepository
    : IBaseRepository<ShippingSystemConfig>
{
    // Config ngưỡng oversized admin cấu hình gần nhất; null nếu chưa cấu hình
    Task<ShippingSystemConfig?> GetSystemConfigAsync();
}
