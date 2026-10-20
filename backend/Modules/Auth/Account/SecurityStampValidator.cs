using System.Security.Claims;
using ef;
using es;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

// JWT sống 1 giờ; đổi/đặt lại mật khẩu phải làm token cũ hết hiệu lực ngay (bị lộ mật khẩu → đổi → kẻ gian mất quyền).
// Token mang claim "sstamp" = User.SecurityStamp lúc đăng nhập; mỗi request so với stamp hiện tại.
// Cache trong bộ nhớ 30 giây / user để không hỏi DB mỗi request; đổi mật khẩu xóa cache ngay trên instance đó
// (instance khác chậm tối đa 30 giây).
public static class SecurityStampValidator
{
    public const string ClaimType = "sstamp";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    private static string CacheKey(int userId) => $"security-stamp:{userId}";

    public static void Evict(IMemoryCache cache, int userId) => cache.Remove(CacheKey(userId));

    // true = token còn hợp lệ. User chưa từng đổi mật khẩu: stamp null, token không có claim → hợp lệ.
    public static async Task<bool> IsCurrentAsync(ClaimsPrincipal principal, StoreDbContext db, IMemoryCache cache, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return false;

        if (!cache.TryGetValue(CacheKey(userId), out (bool Exists, string? Stamp) current))
        {
            var row = await db.Set<User>().AsNoTracking()
                .Where(x => x.Id == userId)
                .Select(x => new { x.SecurityStamp, Inactive = x.LockedAt != null || x.DeletedAt != null })
                .SingleOrDefaultAsync(cancellationToken);
            // Khóa / đóng tài khoản (s15c) coi như không còn tài khoản hoạt động
            current = (row != null && !row.Inactive, row?.SecurityStamp);
            cache.Set(CacheKey(userId), current, CacheDuration);
        }

        if (!current.Exists)
            return false;   // tài khoản đã bị xóa / đóng / khóa

        return string.Equals(current.Stamp ?? "", principal.FindFirstValue(ClaimType) ?? "", StringComparison.Ordinal);
    }

    // Gắn vào JwtBearerEvents.OnTokenValidated (Program.cs)
    public static async Task OnTokenValidated(TokenValidatedContext context)
    {
        var services = context.HttpContext.RequestServices;
        if (context.Principal == null ||
            !await IsCurrentAsync(context.Principal, services.GetRequiredService<StoreDbContext>(),
                services.GetRequiredService<IMemoryCache>(), context.HttpContext.RequestAborted))
        {
            context.Fail("Phiên đăng nhập đã hết hiệu lực, vui lòng đăng nhập lại.");
        }
    }
}
