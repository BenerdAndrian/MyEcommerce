using System.ComponentModel.DataAnnotations;
using System.Net;
using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

// Yêu cầu xóa tài khoản của khách (s15u; user 2026-10-23 + 2026-10-24 "làm nếu thấy hợp lý"):
// - Khách gửi yêu cầu (mật khẩu hiện tại + lý do không bắt buộc, có mẫu) → đăng xuất mọi phiên, email báo ngày xóa.
// - Thời gian chờ = business setting Accounts.DeletionGraceDays (mặc định 30, 0 = xóa ngay), snapshot lúc yêu cầu.
// - Đăng nhập lại trong thời gian chờ = hủy yêu cầu (email báo). Hết hạn → worker đóng tài khoản bằng luồng đóng sẵn có
//   (ẩn danh, giữ đơn). Còn việc dở lúc yêu cầu → 409 kèm danh sách (user 2026-10-24); việc dở phát sinh trong thời
//   gian chờ (hiếm: khách đã bị đăng xuất) → chờ tới khi xong, báo khách một lần.
// - Admin cuối cùng không gửi yêu cầu được (409). Admin vẫn có thể đóng tài khoản ngay (DELETE api/User/{id}).

// Luật thuần
public static class AccountDeletionRules
{
    public const int MaxReasonLength = 500;

    public static bool HasPendingRequest(User user) => user.DeletedAt == null && user.DeletionScheduledAt != null;

    public static bool IsDue(User user, DateTime now) => HasPendingRequest(user) && user.DeletionScheduledAt <= now;

    public static DateTime ScheduledAt(DateTime requestedAt, int graceDays) => requestedAt.AddDays(Math.Max(0, graceDays));

    public static string? NormalizeReason(string? reason)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;
        if (trimmed.Length > MaxReasonLength)
            throw new BadRequestException($"Lý do tối đa {MaxReasonLength} ký tự.");
        return trimmed;
    }
}

// ---------- DTO ----------
public class AccountDeletionRequestDto
{
    [Required]
    public string CurrentPassword { get; set; } = null!;
    // Lý do không bắt buộc: chọn mẫu (GET api/Auth/deletion-reasons) và/hoặc tự nhập
    public int? ReasonTemplateId { get; set; }
    [StringLength(AccountDeletionRules.MaxReasonLength)]
    public string? Reason { get; set; }
}

public class AccountDeletionStatusDto
{
    // true = đã xóa ngay (thời gian chờ 0)
    public bool Closed { get; set; }
    public DateTime? RequestedAt { get; set; }
    public DateTime? ScheduledAt { get; set; }
    public int GraceDays { get; set; }
}

public class AccountDeletionReasonDto
{
    public int ReasonTemplateId { get; set; }
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
}

// ---------- Service ----------
public interface IAccountDeletionService
{
    Task<AccountDeletionStatusDto> RequestAsync(AccountDeletionRequestDto request, CancellationToken cancellationToken = default);
    Task<List<AccountDeletionReasonDto>> GetReasonsAsync(CancellationToken cancellationToken = default);
    // Gọi khi đăng nhập thành công: hủy yêu cầu đang chờ (true = vừa hủy)
    Task<bool> CancelOnLoginAsync(User user, CancellationToken cancellationToken = default);
    // Đóng các tài khoản có yêu cầu đến hạn; trả số tài khoản đã đóng
    Task<int> ProcessDueAsync(DateTime? now = null, CancellationToken cancellationToken = default);
}

public class AccountDeletionService(
    StoreDbContext db,
    ICurrentUserService currentUser,
    IAccountStatusService accountStatus,
    IBusinessSettingsService settings,
    IReasonTemplateService reasons,
    IEmailSender emailSender,
    IMemoryCache cache,
    TimeProvider timeProvider,
    ILogger<AccountDeletionService> logger) : IAccountDeletionService
{
    private const int BatchSize = 50;
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<AccountDeletionStatusDto> RequestAsync(AccountDeletionRequestDto request, CancellationToken cancellationToken = default)
    {
        var user = await db.Set<User>().SingleOrDefaultAsync(x => x.Id == currentUser.UserId, cancellationToken);
        if (user == null || AccountStatusRules.IsDeleted(user))
            throw new NotFoundException("Không tìm thấy tài khoản.");
        // Phiên bị chiếm không đủ để xóa tài khoản: cần mật khẩu hiện tại
        if (!PasswordHashing.Verify(request.CurrentPassword, user.HashedPassword))
            throw new BadRequestException("Mật khẩu hiện tại không đúng.");

        var reason = AccountDeletionRules.NormalizeReason(await reasons.ResolveAsync(ReasonPurpose.AccountDeletion,
            new ReasonInput(request.ReasonTemplateId, request.Reason), required: false));
        var graceDays = await settings.GetIntAsync(BusinessSettingKeys.AccountDeletionGraceDays, cancellationToken);

        if (graceDays <= 0)
        {
            // Không có thời gian chờ: xóa ngay như trước s15u (còn việc dở → 409 kèm lý do)
            await accountStatus.CloseAccountAsync(user.Id, cancellationToken);
            return new AccountDeletionStatusDto { Closed = true };
        }

        // User 2026-10-24: còn việc dở (đơn chưa kết thúc, đổi / trả đang mở, hoàn tiền chưa xong, Admin cuối) → từ chối
        // yêu cầu, báo khách từng việc phải xong trước
        var blockers = await accountStatus.GetClosureBlockersAsync(user.Id, cancellationToken);
        if (blockers.Count > 0)
            throw new ConflictException(AccountStatusRules.ClosureBlockedMessage(blockers));

        if (!AccountDeletionRules.HasPendingRequest(user))
        {
            user.DeletionRequestedAt = Now;
            user.DeletionScheduledAt = AccountDeletionRules.ScheduledAt(Now, graceDays);
            user.DeletionReason = reason;
            user.DeletionBlockedNotifiedAt = null;
            // Đăng xuất mọi phiên: lần đăng nhập kế tiếp mới là "quay lại" (hủy yêu cầu)
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            user.UpdatedAt = Now;
            await db.SaveChangesAsync(cancellationToken);
            SecurityStampValidator.Evict(cache, user.Id);

            await emailSender.SendSafelyAsync(logger, user.Email, "Đã nhận yêu cầu xóa tài khoản",
                $"<p>Tài khoản <b>{WebUtility.HtmlEncode(user.UserName)}</b> sẽ được xóa vào {user.DeletionScheduledAt:dd/MM/yyyy HH:mm} (UTC).</p>" +
                "<p>Nếu đổi ý, bạn chỉ cần đăng nhập lại trước thời điểm đó, yêu cầu sẽ được hủy.</p>" +
                "<p>Lịch sử đơn hàng được cửa hàng lưu theo quy định kế toán, thông tin cá nhân trên tài khoản sẽ bị xóa.</p>",
                cancellationToken);
        }

        return new AccountDeletionStatusDto
        {
            RequestedAt = user.DeletionRequestedAt,
            ScheduledAt = user.DeletionScheduledAt,
            GraceDays = graceDays
        };
    }

    public async Task<List<AccountDeletionReasonDto>> GetReasonsAsync(CancellationToken cancellationToken = default) =>
        (await reasons.QueryAsync(ReasonPurpose.AccountDeletion, activeOnly: true))
        .Select(x => new AccountDeletionReasonDto { ReasonTemplateId = x.ReasonTemplateId, Title = x.Title, Text = x.Text })
        .ToList();

    public async Task<bool> CancelOnLoginAsync(User user, CancellationToken cancellationToken = default)
    {
        if (!AccountDeletionRules.HasPendingRequest(user))
            return false;

        // ⚙️ Cập nhật có điều kiện: nếu worker đã giành quyền đóng (transaction đang chạy) thì lệnh này chờ rồi thấy
        // 0 dòng; token cấp sau đó vẫn bị từ chối vì SecurityStamp đã đổi + DeletedAt
        var cancelled = await db.Set<User>()
            .Where(x => x.Id == user.Id && x.DeletedAt == null && x.DeletionScheduledAt != null)
            .ExecuteUpdateAsync(x => x
                .SetProperty(u => u.DeletionRequestedAt, (DateTime?)null)
                .SetProperty(u => u.DeletionScheduledAt, (DateTime?)null)
                .SetProperty(u => u.DeletionReason, (string?)null)
                .SetProperty(u => u.DeletionBlockedNotifiedAt, (DateTime?)null)
                .SetProperty(u => u.UpdatedAt, Now), cancellationToken) == 1;

        if (cancelled)
            await emailSender.SendSafelyAsync(logger, user.Email, "Đã hủy yêu cầu xóa tài khoản",
                $"<p>Bạn vừa đăng nhập nên yêu cầu xóa tài khoản <b>{WebUtility.HtmlEncode(user.UserName)}</b> đã được hủy.</p>" +
                "<p>Nếu không phải bạn đăng nhập, hãy đổi mật khẩu ngay.</p>",
                cancellationToken);
        return cancelled;
    }

    public async Task<int> ProcessDueAsync(DateTime? now = null, CancellationToken cancellationToken = default)
    {
        var at = now ?? Now;
        var due = await db.Set<User>().AsNoTracking()
            .Where(x => x.DeletedAt == null && x.DeletionScheduledAt != null && x.DeletionScheduledAt <= at)
            .OrderBy(x => x.DeletionScheduledAt)
            .Select(x => new { x.Id, x.Email, x.UserName, x.DeletionBlockedNotifiedAt })
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        var closed = 0;
        foreach (var user in due)
        {
            try
            {
                var outcome = await accountStatus.CloseScheduledAsync(user.Id, at, cancellationToken);
                if (outcome.Closed)
                {
                    closed++;
                    continue;
                }
                if (outcome.Blockers.Count == 0 || user.DeletionBlockedNotifiedAt != null)
                    continue;

                // Còn việc dở: giữ yêu cầu, thử lại lần chạy sau; báo khách một lần
                var marked = await db.Set<User>()
                    .Where(x => x.Id == user.Id && x.DeletionScheduledAt != null && x.DeletionBlockedNotifiedAt == null)
                    .ExecuteUpdateAsync(x => x.SetProperty(u => u.DeletionBlockedNotifiedAt, at), cancellationToken);
                if (marked == 1)
                    await emailSender.SendSafelyAsync(logger, user.Email, "Tài khoản chưa thể xóa",
                        $"<p>Đã tới hạn xóa tài khoản <b>{WebUtility.HtmlEncode(user.UserName)}</b> nhưng {WebUtility.HtmlEncode(string.Join("; ", outcome.Blockers))}.</p>" +
                        "<p>Tài khoản sẽ được xóa tự động ngay khi các việc này hoàn tất. Đăng nhập lại nếu bạn muốn hủy yêu cầu.</p>",
                        cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Một tài khoản lỗi không chặn cả lô; lần chạy sau thử lại
                logger.LogError(ex, "Account deletion failed for user {UserId}.", user.Id);
                db.ChangeTracker.Clear();
            }
        }
        return closed;
    }
}

// Định kỳ đóng các tài khoản có yêu cầu xóa đến hạn
public sealed class AccountDeletionWorker(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<AccountDeletionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, configuration.GetValue("Accounts:DeletionWorkerIntervalMinutes", 60))));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var closed = await scope.ServiceProvider.GetRequiredService<IAccountDeletionService>().ProcessDueAsync(cancellationToken: stoppingToken);
                if (closed > 0)
                    logger.LogInformation("Account deletion worker closed {Count} account(s).", closed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Account deletion worker run failed.");
            }
        }
    }
}

// ---------- API ----------
[ApiController]
public class AccountDeletionController(IAccountDeletionService deletions) : ControllerBase
{
    // Mẫu lý do khách chọn khi xóa tài khoản (không bắt buộc)
    [Authorize]
    [HttpGet("api/Auth/deletion-reasons")]
    public async Task<IActionResult> Reasons(CancellationToken ct) => Ok(await deletions.GetReasonsAsync(ct));

    // Admin chạy ngay việc của AccountDeletionWorker (khi worker nền tắt); idempotent
    [Authorize(Roles = "Admin")]
    [HttpPost("api/admin/accounts/deletions/process")]
    public async Task<IActionResult> Process(CancellationToken ct) => Ok(new { closed = await deletions.ProcessDueAsync(cancellationToken: ct) });
}
