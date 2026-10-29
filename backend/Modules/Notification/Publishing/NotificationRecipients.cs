using ef;
using Microsoft.EntityFrameworkCore;

// Ai nhận thông báo: tách khỏi rule để rule chỉ mô tả "gửi cho nhóm nào". Khi có Shop (marketplace M1)
// thêm ShopStaffAsync(shopId) ở đây, rule đổi nhóm nhận mà không đổi cách gửi.
public interface INotificationRecipients
{
    Task<List<int>> AdminsAsync(CancellationToken cancellationToken);
    // s15v E6: kế toán (role Accountant)
    Task<List<int>> AccountantsAsync(CancellationToken cancellationToken);

    // Nhân viên kho (role Warehouse) được phân công vào các kho này
    Task<List<int>> WarehouseStaffAsync(IReadOnlyCollection<int> warehouseIds, CancellationToken cancellationToken);
}

public sealed class NotificationRecipients(StoreDbContext db) : INotificationRecipients
{
    private const string AdminRole = "Admin";
    private const string WarehouseRole = "Warehouse";

    public Task<List<int>> AdminsAsync(CancellationToken cancellationToken) =>
        UsersInRole(AdminRole).Distinct().ToListAsync(cancellationToken);

    public Task<List<int>> AccountantsAsync(CancellationToken cancellationToken) =>
        UsersInRole(InvoiceSeriesRules.AccountantRole).Distinct().ToListAsync(cancellationToken);

    public Task<List<int>> WarehouseStaffAsync(IReadOnlyCollection<int> warehouseIds, CancellationToken cancellationToken) =>
        db.Set<UserWarehouse>()
            .Where(x => warehouseIds.Contains(x.WarehouseId))
            .Select(x => x.UserId)
            .Where(userId => UsersInRole(WarehouseRole).Contains(userId))
            .Distinct()
            .ToListAsync(cancellationToken);

    // Role hiệu lực = UserRoles ∪ role chính (D2)
    private IQueryable<int> UsersInRole(string role)
    {
        var roleIds = db.Set<es.Role>().Where(x => x.RoleName == role).Select(x => x.Id);
        return db.Set<UserRole>().Where(x => roleIds.Contains(x.RoleId)).Select(x => x.UserId)
            .Union(db.Users.Where(x => roleIds.Contains(x.RoleID)).Select(x => x.Id));
    }
}
