using System.ComponentModel.DataAnnotations;
using System.Net;
using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

// Khóa / mở khóa (Admin) và đóng tài khoản (chủ tài khoản hoặc Admin) — s15c, user duyệt 2026-10-21.
// Quy tắc nằm ở AccountStatusRules; service này nạp dữ liệu → gọi quy tắc → lưu → email báo.
// ⚙️ Hiệu lực ngay: đổi SecurityStamp + xóa cache stamp → JWT đang dùng bị từ chối (instance khác chậm tối đa 30 giây).
public interface IAccountStatusService
{
    Task LockAsync(int userId, ReasonInput? reason, CancellationToken cancellationToken = default);
    Task UnlockAsync(int userId, CancellationToken cancellationToken = default);
    Task CloseAccountAsync(int userId, CancellationToken cancellationToken = default);

    // s15u: việc dở đang chặn đóng tài khoản (rỗng = đóng được) — yêu cầu xóa của khách báo trước cho khách
    Task<IReadOnlyList<string>> GetClosureBlockersAsync(int userId, CancellationToken cancellationToken = default);

    // s15u: đóng tài khoản có yêu cầu xóa đã hết thời gian chờ. Giành quyền bằng cập nhật có điều kiện (yêu cầu còn và
    // đến hạn) trong transaction → không đóng nếu khách vừa đăng nhập hủy yêu cầu. Còn việc dở → không đóng, trả lý do.
    Task<AccountClosureOutcome> CloseScheduledAsync(int userId, DateTime now, CancellationToken cancellationToken = default);
}

public sealed record AccountClosureOutcome(bool Closed, IReadOnlyList<string> Blockers);

public class AccountStatusService(
    StoreDbContext db,
    ICurrentUserService currentUser,
    IEmailSender emailSender,
    IMemoryCache cache,
    TimeProvider timeProvider,
    ILogger<AccountStatusService> logger,
    IReasonTemplateService reasons,
    IEnumerable<IAccountDataAnonymizer> anonymizers) : IAccountStatusService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task LockAsync(int userId, ReasonInput? reason, CancellationToken cancellationToken = default)
    {
        // s15k: mẫu lý do (ReasonPurpose.AccountLock) hoặc tự nhập
        var normalized = AccountStatusRules.NormalizeLockReason(
            await reasons.ResolveAsync(ReasonPurpose.AccountLock, reason, required: false));
        var user = await FindAsync(userId, cancellationToken);
        AccountStatusRules.EnsureCanLock(user, currentUser.UserId, await IsLastActiveAdminAsync(user, cancellationToken));

        var wasLocked = AccountStatusRules.IsLocked(user);
        user.LockedAt ??= Now;
        user.LockReason = normalized;
        user.LockedByUserId = currentUser.UserId;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.UpdatedAt = Now;
        await db.SaveChangesAsync(cancellationToken);
        SecurityStampValidator.Evict(cache, user.Id);

        if (!wasLocked)
            await emailSender.SendSafelyAsync(logger, user.Email, "Tài khoản đã bị khóa",
                $"<p>Tài khoản <b>{WebUtility.HtmlEncode(user.UserName)}</b> đã bị khóa.</p><p>Lý do: {WebUtility.HtmlEncode(normalized)}</p><p>Vui lòng liên hệ cửa hàng nếu cần hỗ trợ.</p>",
                cancellationToken);
    }

    public async Task UnlockAsync(int userId, CancellationToken cancellationToken = default)
    {
        var user = await FindAsync(userId, cancellationToken);
        if (!AccountStatusRules.IsLocked(user))
            return;   // đã mở: không làm gì (idempotent)

        user.LockedAt = null;
        user.LockReason = null;
        user.LockedByUserId = null;
        user.UpdatedAt = Now;
        await db.SaveChangesAsync(cancellationToken);
        SecurityStampValidator.Evict(cache, user.Id);

        await emailSender.SendSafelyAsync(logger, user.Email, "Tài khoản đã được mở khóa",
            $"<p>Tài khoản <b>{WebUtility.HtmlEncode(user.UserName)}</b> đã được mở khóa, bạn có thể đăng nhập lại.</p>",
            cancellationToken);
    }

    public async Task CloseAccountAsync(int userId, CancellationToken cancellationToken = default)
    {
        var user = await FindAsync(userId, cancellationToken);
        var blockers = await BlockersAsync(user, cancellationToken);
        if (blockers.Count > 0)
            throw new ConflictException(AccountStatusRules.ClosureBlockedMessage(blockers));
        await CloseAsync(user, claimScheduledBefore: null, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetClosureBlockersAsync(int userId, CancellationToken cancellationToken = default) =>
        await BlockersAsync(await FindAsync(userId, cancellationToken), cancellationToken);

    public async Task<AccountClosureOutcome> CloseScheduledAsync(int userId, DateTime now, CancellationToken cancellationToken = default)
    {
        var user = await db.Set<User>().SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user == null || !AccountDeletionRules.IsDue(user, now))
            return new AccountClosureOutcome(false, []);
        var blockers = await BlockersAsync(user, cancellationToken);
        if (blockers.Count > 0)
            return new AccountClosureOutcome(false, blockers);
        return new AccountClosureOutcome(await CloseAsync(user, claimScheduledBefore: now, cancellationToken), []);
    }

    private async Task<IReadOnlyList<string>> BlockersAsync(User user, CancellationToken cancellationToken)
    {
        // Mảng cục bộ: EF dịch thành tham số IN (...)
        var finished = AccountStatusRules.FinishedOrderStatuses.ToArray();
        var openAfterSale = AccountStatusRules.OpenAfterSaleStatuses.ToArray();
        var openRefund = AccountStatusRules.OpenRefundStatuses.ToArray();
        var facts = new AccountClosureFacts(
            await db.Set<Order>().CountAsync(x => x.UserID == user.Id &&
                !finished.Contains(x.OrderFulfillmentStatus), cancellationToken),
            await db.Set<AfterSales>().CountAsync(x => x.UserId == user.Id &&
                openAfterSale.Contains(x.AfterSaleRequestStatus), cancellationToken),
            await db.Set<PaymentRefund>().CountAsync(x =>
                openRefund.Contains(x.Status) &&
                db.Set<Order>().Any(o => o.Id == x.OrderId && o.UserID == user.Id), cancellationToken),
            await IsLastActiveAdminAsync(user, cancellationToken));

        return AccountStatusRules.ClosureBlockers(facts);
    }

    // claimScheduledBefore != null: đóng theo yêu cầu xóa đến hạn — chỉ khi yêu cầu vẫn còn (khách chưa đăng nhập hủy)
    private async Task<bool> CloseAsync(User user, DateTime? claimScheduledBefore, CancellationToken cancellationToken)
    {
        var originalEmail = user.Email;
        var originalName = user.UserName;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            // ⚙️ Giành quyền: cập nhật có điều kiện giữ khóa dòng tới hết transaction; đăng nhập hủy yêu cầu chạy sau
            // sẽ không thấy yêu cầu nữa, chạy trước thì ở đây 0 dòng → không đóng
            if (claimScheduledBefore is DateTime due &&
                await db.Set<User>()
                    .Where(x => x.Id == user.Id && x.DeletedAt == null && x.DeletionScheduledAt != null && x.DeletionScheduledAt <= due)
                    .ExecuteUpdateAsync(x => x.SetProperty(u => u.DeletionScheduledAt, (DateTime?)null), cancellationToken) == 0)
                return false;

            // Dữ liệu cá nhân gắn với tài khoản: xóa. Đơn hàng giữ snapshot người nhận (chứng từ giao hàng / kế toán).
            await db.Set<UserAddress>().Where(x => x.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
            var cartIds = db.Set<Cart>().Where(x => x.UserID == user.Id).Select(x => x.Id);
            await db.Set<CartItem>().Where(x => cartIds.Contains(x.CartID)).ExecuteDeleteAsync(cancellationToken);
            await db.Set<Cart>().Where(x => x.UserID == user.Id).ExecuteDeleteAsync(cancellationToken);
            await db.Set<WishList>().Where(x => x.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
            await db.Set<UserFavoriteProduct>().Where(x => x.UserID == user.Id).ExecuteDeleteAsync(cancellationToken);
            await db.Set<UserNotification>().Where(x => x.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
            await db.Set<UserToken>().Where(x => x.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
            await db.Set<UserWarehouse>().Where(x => x.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);

            foreach (var anonymizer in anonymizers)
                await anonymizer.AnonymizeAsync(user.Id, cancellationToken);

            user.UserName = AccountStatusRules.AnonymizedUserName(user.Id);
            user.Email = AccountStatusRules.AnonymizedEmail(user.Id);
            // Không phải hash hợp lệ → mọi mật khẩu đều sai (cùng cách khóa user demo)
            user.HashedPassword = PasswordHashing.DisabledPasswordMarker;
            user.AvatarUrl = null;
            user.PendingEmail = null;
            user.EmailConfirmedAt = null;
            user.LockedAt = null;
            user.LockReason = null;
            user.LockedByUserId = null;
            user.DeletedAt = Now;
            // Yêu cầu xóa đã xong: bỏ cả lý do (chữ khách tự nhập có thể chứa thông tin cá nhân)
            user.DeletionRequestedAt = null;
            user.DeletionReason = null;
            user.DeletionScheduledAt = null;
            user.DeletionBlockedNotifiedAt = null;
            user.DeletionReminderSentAt = null;
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            user.UpdatedAt = Now;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        SecurityStampValidator.Evict(cache, user.Id);
        await emailSender.SendSafelyAsync(logger, originalEmail, "Tài khoản đã được xóa",
            $"<p>Tài khoản <b>{WebUtility.HtmlEncode(originalName)}</b> đã được xóa. Lịch sử đơn hàng được cửa hàng lưu theo quy định kế toán, thông tin cá nhân trên tài khoản đã được xóa.</p>",
            cancellationToken);
        return true;
    }

    private async Task<User> FindAsync(int userId, CancellationToken cancellationToken)
    {
        var user = await db.Set<User>().SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user == null || AccountStatusRules.IsDeleted(user))
            throw new NotFoundException("Không tìm thấy tài khoản.");
        return user;
    }

    // Admin hiệu lực = role chính hoặc UserRoles; "còn hoạt động" = chưa khóa, chưa xóa
    private async Task<bool> IsLastActiveAdminAsync(User user, CancellationToken cancellationToken)
    {
        var activeAdminIds = await db.Set<User>()
            .Where(x => x.DeletedAt == null && x.LockedAt == null &&
                (x.Role.RoleName == "Admin" ||
                 db.Set<UserRole>().Any(ur => ur.UserId == x.Id && db.Set<Role>().Any(r => r.Id == ur.RoleId && r.RoleName == "Admin"))))
            .Select(x => x.Id)
            .Take(2)
            .ToListAsync(cancellationToken);
        return activeAdminIds.Count == 1 && activeAdminIds[0] == user.Id;
    }
}

public class LockAccountDto
{
    // s15k: chọn mẫu lý do và/hoặc tự nhập (ít nhất một)
    public int? ReasonTemplateId { get; set; }

    [StringLength(AccountStatusRules.MaxLockReasonLength)]
    public string? Reason { get; set; }
}


