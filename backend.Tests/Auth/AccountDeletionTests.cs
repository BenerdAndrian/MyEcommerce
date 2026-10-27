using System.Security.Claims;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Auth;

// Yêu cầu xóa tài khoản + thời gian chờ (s15u): yêu cầu → đăng xuất mọi phiên → hết hạn thì worker đóng (ẩn danh);
// đăng nhập lại trong thời gian chờ = hủy; còn việc dở → chờ, báo khách 1 lần; Admin cuối cùng 409; mẫu lý do.
public class AccountDeletionTests
{
    private const int AdminId = 1;
    private const int CustomerWithOrdersId = 3;
    private const string Password = "Test-Pass-123!";

    private static IAccountDeletionService Deletions(IServiceProvider sp) => sp.GetRequiredService<IAccountDeletionService>();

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
            SecurityStamp = "stamp-before",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.Add(user);
        await db.SaveChangesAsync();
        db.Add(new UserRole { UserId = user.Id, RoleId = customerRole.Id });
        await db.SaveChangesAsync();
        return user.Id;
    }

    private static async Task SetPasswordAsync(AppHarness app, int userId)
    {
        await using var db = app.CreateDbContext();
        var user = await db.Users.SingleAsync(x => x.Id == userId);
        user.HashedPassword = PasswordHashing.Hash(Password);
        await db.SaveChangesAsync();
    }

    private static async Task<es.User> UserAsync(AppHarness app, int userId)
    {
        await using var db = app.CreateDbContext();
        return await db.Users.AsNoTracking().SingleAsync(x => x.Id == userId);
    }

    private static Task<LoginResponseDto> LoginAsync(AppHarness app, string userName) =>
        app.RunAsync(sp => sp.GetRequiredService<IAuthService>().LoginAsync(new LoginRequestDto { Username = userName, Password = Password }));

    private static Task<AccountDeletionStatusDto> RequestAsync(AppHarness app, int userId, string role = "Customer", int? templateId = null, string? reason = null)
    {
        app.ActAs(userId, role);
        return app.RunAsync(sp => Deletions(sp).RequestAsync(new AccountDeletionRequestDto { CurrentPassword = Password, ReasonTemplateId = templateId, Reason = reason }));
    }

    private static Task<int> ProcessAsync(AppHarness app, DateTime now) => app.RunAsync(sp => Deletions(sp).ProcessDueAsync(now));

    private static Task<bool> TokenStillValidAsync(AppHarness app, int userId, string? stamp) =>
        app.RunAsync(sp => SecurityStampValidator.IsCurrentAsync(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(SecurityStampValidator.ClaimType, stamp ?? "")])),
            sp.GetRequiredService<ef.StoreDbContext>(), new MemoryCache(new MemoryCacheOptions())));

    [Fact]
    public async Task Request_signs_out_waits_the_grace_period_then_the_worker_closes_the_account()
    {
        await using var app = new AppHarness();
        var userId = await AddCustomerAsync(app, "bye_soon");
        Assert.True(await TokenStillValidAsync(app, userId, "stamp-before"));

        app.ActAs(userId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Deletions(sp).RequestAsync(new AccountDeletionRequestDto { CurrentPassword = "wrong-Pass-1!" })));
        var before = DateTime.UtcNow;
        var status = await RequestAsync(app, userId, reason: "  Không dùng nữa  ");

        // Mặc định 30 ngày, snapshot trên tài khoản; chưa xóa; mọi phiên bị đăng xuất; email báo ngày xóa
        Assert.Equal((false, 30), (status.Closed, status.GraceDays));
        var user = await UserAsync(app, userId);
        Assert.Null(user.DeletedAt);
        Assert.Equal("Không dùng nữa", user.DeletionReason);
        Assert.InRange(user.DeletionScheduledAt!.Value, before.AddDays(30), DateTime.UtcNow.AddDays(30));
        Assert.False(await TokenStillValidAsync(app, userId, "stamp-before"));
        Assert.Contains(app.Emails.Sent, x => x.To == "bye_soon@example.com" && x.Subject == "Đã nhận yêu cầu xóa tài khoản");

        // Admin thấy yêu cầu đang chờ
        app.ActAs(AdminId, "Admin");
        var pending = await app.RunAsync(sp => sp.GetRequiredService<IUserService>().GetUsers(new UserQueryDto { Status = "pendingDeletion" }));
        Assert.Equal(user.DeletionScheduledAt, Assert.Single(pending.Items, x => x.UserID == userId).DeletionScheduledAt);

        // Chưa tới hạn → không làm gì; tới hạn → đóng (ẩn danh, bỏ dấu vết yêu cầu); chạy lại không làm gì
        Assert.Equal(0, await ProcessAsync(app, DateTime.UtcNow.AddDays(29)));
        Assert.Null((await UserAsync(app, userId)).DeletedAt);
        Assert.Equal(1, await ProcessAsync(app, DateTime.UtcNow.AddDays(31)));
        var closed = await UserAsync(app, userId);
        Assert.NotNull(closed.DeletedAt);
        Assert.Equal(($"deleted-user-{userId}", (DateTime?)null, (string?)null), (closed.UserName, closed.DeletionScheduledAt, closed.DeletionReason));
        Assert.Contains(app.Emails.Sent, x => x.To == "bye_soon@example.com" && x.Subject == "Tài khoản đã được xóa");
        Assert.Equal(0, await ProcessAsync(app, DateTime.UtcNow.AddDays(31)));
        await Assert.ThrowsAsync<UnauthorizedException>(() => LoginAsync(app, "bye_soon"));
    }

    [Fact]
    public async Task Logging_in_during_the_grace_period_cancels_the_request()
    {
        await using var app = new AppHarness();
        var userId = await AddCustomerAsync(app, "changed_mind");
        await RequestAsync(app, userId);

        var login = await LoginAsync(app, "changed_mind");
        Assert.True(login.DeletionRequestCancelled);
        var user = await UserAsync(app, userId);
        Assert.Equal(((DateTime?)null, (DateTime?)null, (string?)null), (user.DeletionRequestedAt, user.DeletionScheduledAt, user.DeletionReason));
        Assert.Contains(app.Emails.Sent, x => x.To == "changed_mind@example.com" && x.Subject == "Đã hủy yêu cầu xóa tài khoản");

        // Không còn gì để xóa, kể cả khi worker cầm mốc cũ (giành quyền thất bại); đăng nhập lần sau không báo hủy nữa
        Assert.Equal(0, await ProcessAsync(app, DateTime.UtcNow.AddDays(31)));
        Assert.False((await app.RunAsync(sp => sp.GetRequiredService<IAccountStatusService>().CloseScheduledAsync(userId, DateTime.UtcNow.AddDays(31)))).Closed);
        Assert.Null((await UserAsync(app, userId)).DeletedAt);
        Assert.False((await LoginAsync(app, "changed_mind")).DeletionRequestCancelled);
    }

    [Fact]
    public async Task Unfinished_work_keeps_the_account_until_done_and_the_customer_is_told_once()
    {
        await using var app = new AppHarness();
        await SetPasswordAsync(app, CustomerWithOrdersId);

        // Còn đơn chưa xong: từ chối yêu cầu, báo khách việc phải xong trước (user 2026-10-24); không ghi gì
        var refused = await Assert.ThrowsAsync<ConflictException>(() => RequestAsync(app, CustomerWithOrdersId));
        Assert.StartsWith("Chưa thể xóa tài khoản:", refused.Message);
        Assert.Contains("đơn hàng chưa hoàn tất", refused.Message);
        Assert.Null((await UserAsync(app, CustomerWithOrdersId)).DeletionScheduledAt);

        // Việc dở phát sinh trong thời gian chờ (giả lập yêu cầu đã ghi) → worker không xóa, báo khách 1 lần
        await using (var db = app.CreateDbContext())
        {
            var u = await db.Users.SingleAsync(x => x.Id == CustomerWithOrdersId);
            (u.DeletionRequestedAt, u.DeletionScheduledAt) = (DateTime.UtcNow, DateTime.UtcNow.AddDays(30));
            await db.SaveChangesAsync();
        }

        var due = DateTime.UtcNow.AddDays(31);
        Assert.Equal(0, await ProcessAsync(app, due));
        Assert.Equal(0, await ProcessAsync(app, due.AddHours(1)));
        var user = await UserAsync(app, CustomerWithOrdersId);
        Assert.Null(user.DeletedAt);
        Assert.NotNull(user.DeletionScheduledAt);   // vẫn chờ, sẽ đóng khi xong việc
        Assert.Equal(due, user.DeletionBlockedNotifiedAt);
        Assert.Single(app.Emails.Sent, x => x.To == user.Email && x.Subject == "Tài khoản chưa thể xóa");
    }

    [Fact]
    public async Task A_reminder_is_sent_once_a_few_days_before_deletion_and_resets_with_a_new_request()
    {
        await using var app = new AppHarness();
        var userId = await AddCustomerAsync(app, "remind_me");
        await RequestAsync(app, userId);
        var scheduled = (await UserAsync(app, userId)).DeletionScheduledAt!.Value;
        Task<int> RemindAsync(DateTime now) => app.RunAsync(sp => Deletions(sp).SendRemindersAsync(now));
        int Reminders() => app.Emails.Sent.Count(x => x.To == "remind_me@example.com" && x.Subject == "Tài khoản sắp bị xóa");

        // Mặc định 3 ngày trước hạn: sớm hơn → không nhắc; trong cửa sổ → nhắc 1 lần; chạy lại không gửi trùng
        Assert.Equal(0, await RemindAsync(scheduled.AddDays(-4)));
        Assert.Equal(1, await RemindAsync(scheduled.AddDays(-2)));
        Assert.Equal(0, await RemindAsync(scheduled.AddDays(-1)));
        Assert.Equal(1, Reminders());
        Assert.Equal(scheduled.AddDays(-2), (await UserAsync(app, userId)).DeletionReminderSentAt);

        // Đăng nhập hủy → yêu cầu mới được nhắc lại
        await LoginAsync(app, "remind_me");
        Assert.Null((await UserAsync(app, userId)).DeletionReminderSentAt);
        await RequestAsync(app, userId);
        var next = (await UserAsync(app, userId)).DeletionScheduledAt!.Value;
        Assert.Equal(1, await RemindAsync(next.AddDays(-1)));
        Assert.Equal(2, Reminders());

        // Admin tắt nhắc (0) → không gửi
        await using (var db = app.CreateDbContext())
            await db.Users.Where(x => x.Id == userId).ExecuteUpdateAsync(x => x.SetProperty(u => u.DeletionReminderSentAt, (DateTime?)null));
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.AccountDeletionReminderDays, 0, "test"));
        Assert.Equal(0, await RemindAsync(next.AddDays(-1)));
    }

    [Theory]
    [InlineData(30, 3, -2, true)]    // trong cửa sổ nhắc
    [InlineData(30, 3, -4, false)]   // chưa tới cửa sổ
    [InlineData(30, 3, 1, false)]    // đã quá hạn: worker đóng, không nhắc
    [InlineData(2, 3, -1, false)]    // thời gian chờ ngắn hơn số ngày nhắc: email yêu cầu đã báo ngày xóa
    [InlineData(30, 0, -1, false)]   // tắt nhắc
    public void Reminder_window_rules(int graceDays, int reminderDays, int daysFromSchedule, bool expected)
    {
        var requested = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        var user = new es.User { DeletionRequestedAt = requested, DeletionScheduledAt = AccountDeletionRules.ScheduledAt(requested, graceDays) };
        Assert.Equal(expected, AccountDeletionRules.IsReminderDue(user, user.DeletionScheduledAt!.Value.AddDays(daysFromSchedule), reminderDays));
    }

    [Fact]
    public async Task The_last_active_admin_cannot_request_deletion()
    {
        await using var app = new AppHarness();
        await SetPasswordAsync(app, AdminId);
        var error = await Assert.ThrowsAsync<ConflictException>(() => RequestAsync(app, AdminId, "Admin"));
        Assert.Contains(AccountStatusRules.LastActiveAdminBlocker, error.Message);
        Assert.Null((await UserAsync(app, AdminId)).DeletionScheduledAt);
    }

    [Fact]
    public async Task Customers_pick_a_reason_template_and_wrong_purpose_templates_are_refused()
    {
        await using var app = new AppHarness();
        int otherPurposeId;
        await using (var db = app.CreateDbContext())
        {
            await DefaultReasonTemplates.SeedAsync(db, DateTime.UtcNow);
            otherPurposeId = (await db.Set<ReasonTemplate>().AsNoTracking().FirstAsync(x => x.Purpose == ReasonPurpose.AccountLock)).Id;
        }
        var userId = await AddCustomerAsync(app, "with_reason");
        app.ActAs(userId, "Customer");
        var reasons = await app.RunAsync(sp => Deletions(sp).GetReasonsAsync());
        Assert.Equal(5, reasons.Count);

        await Assert.ThrowsAsync<BadRequestException>(() => RequestAsync(app, userId, templateId: otherPurposeId));
        await RequestAsync(app, userId, templateId: reasons[0].ReasonTemplateId);
        Assert.Equal(reasons[0].Text, (await UserAsync(app, userId)).DeletionReason);
    }

    [Theory]
    [InlineData(" ", null)]
    [InlineData(" a ", "a")]
    public void Reason_is_optional_and_trimmed(string input, string? expected) =>
        Assert.Equal(expected, AccountDeletionRules.NormalizeReason(input));

    [Fact]
    public void Too_long_reason_is_refused() =>
        Assert.Throws<BadRequestException>(() => AccountDeletionRules.NormalizeReason(new string('x', AccountDeletionRules.MaxReasonLength + 1)));
}
