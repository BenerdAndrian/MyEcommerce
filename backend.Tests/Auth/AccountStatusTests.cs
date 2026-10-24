using System.Security.Claims;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Auth;

// Khóa / mở khóa / đóng tài khoản (s15c): quy tắc trong AccountStatusRules, luồng thật qua DI (AppHarness).
public class AccountStatusTests
{
    private const int AdminId = 1;
    private const int CustomerWithOrdersId = 3;
    private const string Password = "Test-Pass-123!";

    private static IAccountStatusService Status(IServiceProvider sp) => sp.GetRequiredService<IAccountStatusService>();

    private static async Task<int> AddCustomerAsync(AppHarness app, string userName)
    {
        await using var db = app.CreateDbContext();
        var customerRole = await db.Set<es.Role>().SingleAsync(x => x.RoleName == "Customer");
        var user = new es.User
        {
            UserName = userName,
            Email = $"{userName}@example.com",
            HashedPassword = PasswordHashing.Hash(Password),
            RoleID = customerRole.Id,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.Add(user);
        await db.SaveChangesAsync();
        db.Add(new UserRole { UserId = user.Id, RoleId = customerRole.Id });
        await db.SaveChangesAsync();
        return user.Id;
    }

    private static Task<LoginResponseDto> LoginAsync(AppHarness app, string userName) =>
        app.RunAsync(sp => sp.GetRequiredService<IAuthService>().LoginAsync(new LoginRequestDto { Username = userName, Password = Password }));

    private static Task<bool> TokenStillValidAsync(AppHarness app, int userId, string? stamp) =>
        app.RunAsync(sp => SecurityStampValidator.IsCurrentAsync(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(SecurityStampValidator.ClaimType, stamp ?? "")])),
            sp.GetRequiredService<ef.StoreDbContext>(), new MemoryCache(new MemoryCacheOptions())));

    [Fact]
    public async Task Locked_account_cannot_log_in_or_use_its_token_until_unlocked()
    {
        await using var app = new AppHarness();
        var userId = await AddCustomerAsync(app, "lock_me");
        await LoginAsync(app, "lock_me");
        Assert.True(await TokenStillValidAsync(app, userId, null));

        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Status(sp).LockAsync(userId, "  ")));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Status(sp).LockAsync(AdminId, "tự khóa")));
        await app.RunAsync(sp => Status(sp).LockAsync(userId, "Spam đơn hàng"));

        // Token cũ bị từ chối; đăng nhập đúng mật khẩu → 403 kèm lý do; sai mật khẩu vẫn chỉ 401 chung
        Assert.False(await TokenStillValidAsync(app, userId, null));
        var locked = await Assert.ThrowsAsync<ForbiddenException>(() => LoginAsync(app, "lock_me"));
        Assert.Contains("Spam đơn hàng", locked.Message);
        await Assert.ThrowsAsync<UnauthorizedException>(() => app.RunAsync(sp => sp.GetRequiredService<IAuthService>()
            .LoginAsync(new LoginRequestDto { Username = "lock_me", Password = "wrong-Pass-1!" })));
        Assert.Contains(app.Emails.Sent, x => x.To == "lock_me@example.com" && x.Subject == "Tài khoản đã bị khóa");

        var lockedList = await app.RunAsync(sp => sp.GetRequiredService<IUserService>().GetUsers(new UserQueryDto { Status = "locked" }));
        Assert.Contains(lockedList.Items, x => x.UserID == userId && x.LockReason == "Spam đơn hàng");
        var activeList = await app.RunAsync(sp => sp.GetRequiredService<IUserService>().GetUsers(new UserQueryDto()));
        Assert.DoesNotContain(activeList.Items, x => x.UserID == userId);

        await app.RunAsync(sp => Status(sp).UnlockAsync(userId));
        await app.RunAsync(sp => Status(sp).UnlockAsync(userId));   // idempotent
        await LoginAsync(app, "lock_me");
    }

    [Fact]
    public async Task Closing_an_account_anonymizes_personal_data_keeps_orders_and_blocks_login()
    {
        await using var app = new AppHarness();
        var userId = await AddCustomerAsync(app, "close_me");
        await using (var db = app.CreateDbContext())
        {
            db.Add(new UserAddress { UserId = userId, ReceiverName = "Close Me", ReceiverPhone = "0900000000", AddressDetail = "1 Test", CountryId = (await db.Set<es.Countries>().FirstAsync()).Id, ProvinceName = "P", WardName = "W" });
            db.Add(new es.Cart { UserID = userId });
            await db.SaveChangesAsync();
        }

        // s15u: thời gian chờ 0 → yêu cầu xóa của khách đóng ngay (luồng cũ); có thời gian chờ: AccountDeletionTests
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.AccountDeletionGraceDays, 0, "test"));
        app.ActAs(userId, "Customer");
        IAccountDeletionService Deletions(IServiceProvider sp) => sp.GetRequiredService<IAccountDeletionService>();
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Deletions(sp).RequestAsync(new AccountDeletionRequestDto { CurrentPassword = "wrong-Pass-1!" })));
        Assert.True((await app.RunAsync(sp => Deletions(sp).RequestAsync(new AccountDeletionRequestDto { CurrentPassword = Password }))).Closed);

        await using (var db = app.CreateDbContext())
        {
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == userId);
            Assert.Equal(($"deleted-user-{userId}", $"deleted-{userId}@deleted.invalid"), (user.UserName, user.Email));
            Assert.NotNull(user.DeletedAt);
            Assert.False(await db.Set<UserAddress>().AnyAsync(x => x.UserId == userId));
            Assert.False(await db.Set<es.Cart>().AnyAsync(x => x.UserID == userId));
        }
        // Email báo tới địa chỉ cũ; đăng nhập bằng tên cũ / tên mới đều 401; token cũ vô hiệu
        Assert.Contains(app.Emails.Sent, x => x.To == "close_me@example.com" && x.Subject == "Tài khoản đã được xóa");
        await Assert.ThrowsAsync<UnauthorizedException>(() => LoginAsync(app, "close_me"));
        await Assert.ThrowsAsync<UnauthorizedException>(() => LoginAsync(app, $"deleted-user-{userId}"));
        Assert.False(await TokenStillValidAsync(app, userId, null));

        // Đã đóng: không đóng / khóa / sửa lại được
        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Status(sp).CloseAccountAsync(userId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Status(sp).LockAsync(userId, "x")));
        var deleted = await app.RunAsync(sp => sp.GetRequiredService<IUserService>().GetUsers(new UserQueryDto { Status = "deleted" }));
        Assert.Contains(deleted.Items, x => x.UserID == userId);
    }

    [Fact]
    public async Task Account_with_unfinished_orders_cannot_be_closed_and_nothing_changes()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");

        var error = await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Status(sp).CloseAccountAsync(CustomerWithOrdersId)));
        Assert.StartsWith("Chưa thể xóa tài khoản:", error.Message);
        Assert.Contains("đơn hàng chưa hoàn tất", error.Message);

        await using var db = app.CreateDbContext();
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == CustomerWithOrdersId);
        Assert.Null(user.DeletedAt);
        Assert.DoesNotContain("deleted", user.Email);
    }

    [Fact]
    public async Task The_last_active_admin_can_neither_be_locked_nor_closed()
    {
        await using var app = new AppHarness();
        int secondAdminId;
        await using (var db = app.CreateDbContext())
        {
            var adminRole = await db.Set<es.Role>().SingleAsync(x => x.RoleName == "Admin");
            var second = new es.User { UserName = "admin2", Email = "admin2@example.com", HashedPassword = PasswordHashing.Hash(Password), RoleID = adminRole.Id, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            db.Add(second);
            await db.SaveChangesAsync();
            secondAdminId = second.Id;
        }

        // 2 Admin hoạt động: admin2 khóa được admin 1
        app.ActAs(secondAdminId, "Admin");
        await app.RunAsync(sp => Status(sp).LockAsync(AdminId, "rời công ty"));

        // admin2 giờ là Admin hoạt động cuối cùng: không tự đóng được
        var error = await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Status(sp).CloseAccountAsync(secondAdminId)));
        Assert.Contains("Admin còn hoạt động cuối cùng", error.Message);
    }

    [Fact]
    public void Closure_blockers_list_every_open_item()
    {
        Assert.Empty(AccountStatusRules.ClosureBlockers(new AccountClosureFacts(0, 0, 0, false)));
        var all = AccountStatusRules.ClosureBlockers(new AccountClosureFacts(2, 1, 1, true));
        Assert.Equal(4, all.Count);
        Assert.Contains("2 đơn hàng", all[0]);
    }
}
