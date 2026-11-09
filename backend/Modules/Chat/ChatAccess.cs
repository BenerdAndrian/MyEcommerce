using ef;
using es;
using Microsoft.EntityFrameworkCore;

public sealed class ChatAccess(StoreDbContext db, ICurrentUserService user, IBusinessSettingsService settings)
{
    public async Task EnabledAsync(CancellationToken ct)
    {
        if (await settings.GetIntAsync(BusinessSettingKeys.ChatEnabled, ct) != 1)
            throw new NotFoundException("Tính năng chat chưa được bật.");
        if (!await db.Set<User>().AnyAsync(x => x.Id == user.UserId && x.DeletedAt == null && x.LockedAt == null, ct))
            throw new ForbiddenException("Tài khoản không được sử dụng chat.");
    }

    public IQueryable<ChatConversation> Visible(bool staffOnly = false)
    {
        var q = db.Set<ChatConversation>().Where(x => x.CustomerUserId != null);
        if (user.IsInRole("Admin")) return q;
        var roles = user.Roles.ToArray();
        var grants = db.Set<ChatGrant>().Where(g => g.UserId == user.UserId || (g.RoleName != null && roles.Contains(g.RoleName)));
        return q.Where(c => (!staffOnly && c.CustomerUserId == user.UserId) || grants.Any(g => g.StoreId == c.StoreId));
    }

    public async Task StaffAsync(CancellationToken ct)
    {
        await EnabledAsync(ct);
        if (user.IsInRole("Admin")) return;
        var roles = user.Roles.ToArray();
        if (!await db.Set<ChatGrant>().AnyAsync(g => g.UserId == user.UserId || (g.RoleName != null && roles.Contains(g.RoleName)), ct))
            throw new ForbiddenException("Bạn chưa được cấp quyền chat.");
    }

    public async Task<bool> CanStaffAsync(int userId, int? storeId, CancellationToken ct)
        => await StaffIds(storeId).AnyAsync(x => x == userId, ct);

    public IQueryable<int> StaffIds(int? storeId)
    {
        var grants = db.Set<ChatGrant>().Where(g => g.StoreId == storeId);
        var roles = db.Set<Role>().Where(r => r.RoleName == "Admin" || grants.Any(g => g.RoleName == r.RoleName)).Select(r => r.Id);
        var secondary = db.Set<UserRole>().Where(r => roles.Contains(r.RoleId)).Select(r => r.UserId);
        return db.Set<User>().Where(u => u.DeletedAt == null && u.LockedAt == null &&
            (roles.Contains(u.RoleID) || secondary.Contains(u.Id) || grants.Any(g => g.UserId == u.Id))).Select(u => u.Id);
    }

    public void Admin()
    {
        if (!user.IsInRole("Admin")) throw new ForbiddenException("Chỉ Admin thực hiện được thao tác này.");
    }
}

public record ChatContext(ChatContextKind Kind, int Id, int? StoreId);
public interface IChatContextResolver
{
    Task<ChatContext?> ResolveAsync(int customerId, ChatContextKind? kind, int? id, CancellationToken ct);
}

// Read bridge: never runs business mutations on the linked entity and never returns another customer's snapshot.
public sealed class ChatContextResolver(StoreDbContext db, IEnumerable<IChatContextSource> sources) : IChatContextResolver
{
    public async Task<ChatContext?> ResolveAsync(int customerId, ChatContextKind? kind, int? id, CancellationToken ct)
    {
        if (kind == null && id == null) return null;
        if (kind == null || id is not > 0 || !Enum.IsDefined(kind.Value))
            throw new BadRequestException("Ngữ cảnh tin nhắn không hợp lệ.");
        ChatContext? context = kind switch
        {
            ChatContextKind.Order => await db.Set<Order>().Where(x => x.Id == id && x.UserID == customerId)
                .Select(x => new ChatContext(kind.Value, x.Id, x.PickupStoreId ?? x.StoreId)).FirstOrDefaultAsync(ct),
            ChatContextKind.AfterSale => await db.Set<AfterSales>().Where(x => x.Id == id && x.UserId == customerId)
                .Select(x => new ChatContext(kind.Value, x.Id, x.Order.PickupStoreId ?? x.Order.StoreId)).FirstOrDefaultAsync(ct),
            ChatContextKind.Product => await db.Set<Product>().Where(x => x.Id == id && x.IsActive)
                .Select(x => new ChatContext(kind.Value, x.Id, null)).FirstOrDefaultAsync(ct),
            // Ngữ cảnh của module tùy chọn (cửa hàng, đặt bàn): module đó cài nguồn; không bật → không tìm thấy
            _ => sources.FirstOrDefault(x => x.Kind == kind) is { } source ? await source.ResolveAsync(customerId, id.Value, ct) : null
        };
        return context ?? throw new NotFoundException("Không tìm thấy ngữ cảnh của khách hàng.");
    }
}

// Ngữ cảnh tin nhắn thuộc module tùy chọn (Stores: cửa hàng, DineIn: đặt bàn); mỗi module đăng ký nguồn của mình
public interface IChatContextSource
{
    ChatContextKind Kind { get; }
    Task<ChatContext?> ResolveAsync(int customerId, int id, CancellationToken ct);
}
