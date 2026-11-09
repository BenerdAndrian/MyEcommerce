using es;
using Microsoft.EntityFrameworkCore;

namespace backend.Tests.Infrastructure;

// Tài khoản nhân viên cho test: tài khoản khách đã xác thực email + một role bổ sung (Warehouse, Cashier…)
public static class TestUsers
{
    public static async Task<int> AddStaffAsync(AppHarness app, string userName, string roleName)
    {
        await using var db = app.CreateDbContext();
        var customer = await db.Set<Role>().SingleAsync(x => x.RoleName == "Customer");
        var user = new User
        {
            UserName = userName, Email = $"{userName}@example.com", HashedPassword = "!", RoleID = customer.Id,
            EmailConfirmedAt = DateTime.UtcNow, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        db.Add(user);
        await db.SaveChangesAsync();
        db.Add(new UserRole { UserId = user.Id, RoleId = (await db.Set<Role>().SingleAsync(x => x.RoleName == roleName)).Id, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return user.Id;
    }
}
