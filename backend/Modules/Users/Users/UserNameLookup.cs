using ef;
using Microsoft.EntityFrameworkCore;

// Tên đăng nhập theo id để màn hình admin hiện "ai làm" bằng tên thay vì "#id".
// Một truy vấn cho cả danh sách (không gọi lại từng dòng); id không còn người dùng → không có trong kết quả (màn hình hiện #id).
public interface IUserNameLookup
{
    Task<IReadOnlyDictionary<int, string>> GetNamesAsync(IEnumerable<int?> userIds, CancellationToken ct = default);
}

public sealed class UserNameLookup(StoreDbContext db) : IUserNameLookup
{
    public async Task<IReadOnlyDictionary<int, string>> GetNamesAsync(IEnumerable<int?> userIds, CancellationToken ct = default)
    {
        var ids = userIds.Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, string>();
        return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.UserName, ct);
    }
}

public static class UserNameLookupExtensions
{
    // Tên của một id (null khi id rỗng hoặc người dùng đã bị xóa hẳn)
    public static string? NameOf(this IReadOnlyDictionary<int, string> names, int? userId) =>
        userId is int id && names.TryGetValue(id, out var name) ? name : null;
}
