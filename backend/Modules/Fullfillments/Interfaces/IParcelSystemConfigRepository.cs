public interface IParcelSystemConfigRepository : IBaseRepository<ParcelSystemConfig>
{
    // Config giới hạn kích thước parcel admin cấu hình gần nhất; null nếu chưa cấu hình
    Task<ParcelSystemConfig?> GetCurrentAsync();
}
