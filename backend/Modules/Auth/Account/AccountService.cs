using System.ComponentModel.DataAnnotations;
using System.Net;
using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

// Tự phục vụ tài khoản (user duyệt s15): đổi mật khẩu, quên/đặt lại mật khẩu, xác thực email.
// - Token một lần: DB chỉ lưu SHA-256 (UserToken); tạo token mới vô hiệu token cũ cùng mục đích; dùng token bằng
//   UPDATE có điều kiện (UsedAt IS NULL) → 2 request cùng token chỉ 1 bên thành công.
// - Đổi/đặt lại mật khẩu đổi SecurityStamp → mọi JWT cũ hết hiệu lực (SecurityStampValidator).
// - Quên mật khẩu luôn trả cùng một kết quả dù email có tồn tại hay không (không dò được tài khoản).
// - Email gửi SAU khi commit; lỗi gửi chỉ log, khách yêu cầu lại được.
// - Đổi email (user duyệt s15, A): cần mật khẩu hiện tại; email mới chỉ có hiệu lực khi chủ email mới bấm link;
//   email cũ nhận thông báo + link hủy. Xác nhận / hủy đều đổi SecurityStamp (đăng xuất các phiên khác).
// - Đổi / đặt lại mật khẩu gửi email báo cho chủ tài khoản (user duyệt s15, B).
public interface IAccountService
{
    Task ChangePasswordAsync(ChangePasswordDto dto, CancellationToken cancellationToken = default);
    Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default);
    Task ResetPasswordAsync(ResetPasswordDto dto, CancellationToken cancellationToken = default);
    Task SendEmailVerificationAsync(int userId, CancellationToken cancellationToken = default);
    Task VerifyEmailAsync(string token, CancellationToken cancellationToken = default);
    Task RequestEmailChangeAsync(RequestEmailChangeDto dto, CancellationToken cancellationToken = default);
    Task ConfirmEmailChangeAsync(string token, CancellationToken cancellationToken = default);
    Task CancelEmailChangeAsync(string token, CancellationToken cancellationToken = default);
}

public class AccountService(
    StoreDbContext db,
    ICurrentUserService currentUser,
    IEmailSender emailSender,
    IOptions<EmailOptions> emailOptions,
    IMemoryCache cache,
    TimeProvider timeProvider,
    ILogger<AccountService> logger) : IAccountService
{
    private readonly EmailOptions _email = emailOptions.Value;

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task ChangePasswordAsync(ChangePasswordDto dto, CancellationToken cancellationToken = default)
    {
        var user = await db.Set<User>().SingleOrDefaultAsync(x => x.Id == currentUser.UserId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy tài khoản.");

        if (!PasswordHashing.Verify(dto.CurrentPassword, user.HashedPassword))
            throw new BadRequestException("Mật khẩu hiện tại không đúng.");

        if (dto.CurrentPassword == dto.NewPassword)
            throw new BadRequestException("Mật khẩu mới phải khác mật khẩu hiện tại.");

        SetPassword(user, dto.NewPassword);
        await db.SaveChangesAsync(cancellationToken);
        SecurityStampValidator.Evict(cache, user.Id);
        await SendPasswordChangedNoticeAsync(user, cancellationToken);
    }

    public async Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = email.Trim();
        var user = await db.Set<User>().SingleOrDefaultAsync(x => x.Email == normalized, cancellationToken);
        if (user == null)
            return;   // cùng kết quả như khi có tài khoản

        var raw = await IssueTokenAsync(user.Id, UserTokenPurpose.PasswordReset, TimeSpan.FromMinutes(_email.PasswordResetMinutes), cancellationToken);
        var link = $"{_email.FrontendBaseUrl.TrimEnd('/')}/reset-password?token={WebUtility.UrlEncode(raw)}";
        await SendSafelyAsync(user.Email, "Đặt lại mật khẩu",
            $"<p>Xin chào {WebUtility.HtmlEncode(user.UserName)},</p><p>Bấm vào liên kết sau để đặt lại mật khẩu (hiệu lực {_email.PasswordResetMinutes} phút): <a href=\"{link}\">{link}</a></p><p>Nếu bạn không yêu cầu, hãy bỏ qua email này.</p>",
            cancellationToken);
    }

    public async Task ResetPasswordAsync(ResetPasswordDto dto, CancellationToken cancellationToken = default)
    {
        var userId = await ConsumeTokenAsync(dto.Token, UserTokenPurpose.PasswordReset, cancellationToken)
            ?? throw new BadRequestException("Liên kết đặt lại mật khẩu không hợp lệ hoặc đã hết hạn.");

        var user = await db.Set<User>().SingleAsync(x => x.Id == userId, cancellationToken);
        SetPassword(user, dto.NewPassword);
        // Nhận được email đặt lại = chứng minh sở hữu email
        user.EmailConfirmedAt ??= Now;
        await db.SaveChangesAsync(cancellationToken);
        SecurityStampValidator.Evict(cache, user.Id);
        await SendPasswordChangedNoticeAsync(user, cancellationToken);
    }

    public async Task SendEmailVerificationAsync(int userId, CancellationToken cancellationToken = default)
    {
        var user = await db.Set<User>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == userId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy tài khoản.");

        if (user.EmailConfirmedAt != null)
            throw new BadRequestException("Email đã được xác thực.");

        var raw = await IssueTokenAsync(user.Id, UserTokenPurpose.EmailVerification, TimeSpan.FromHours(_email.EmailVerificationHours), cancellationToken);
        var link = $"{_email.FrontendBaseUrl.TrimEnd('/')}/verify-email?token={WebUtility.UrlEncode(raw)}";
        await SendSafelyAsync(user.Email, "Xác thực email",
            $"<p>Xin chào {WebUtility.HtmlEncode(user.UserName)},</p><p>Bấm vào liên kết sau để xác thực email (hiệu lực {_email.EmailVerificationHours} giờ): <a href=\"{link}\">{link}</a></p>",
            cancellationToken);
    }

    public async Task VerifyEmailAsync(string token, CancellationToken cancellationToken = default)
    {
        var userId = await ConsumeTokenAsync(token, UserTokenPurpose.EmailVerification, cancellationToken)
            ?? throw new BadRequestException("Liên kết xác thực không hợp lệ hoặc đã hết hạn.");

        var user = await db.Set<User>().SingleAsync(x => x.Id == userId, cancellationToken);
        user.EmailConfirmedAt ??= Now;
        await db.SaveChangesAsync(cancellationToken);
    }

    // A. Bước 1: chủ tài khoản (đã đăng nhập + đúng mật khẩu) xin đổi email. Chưa đổi gì ở Email.
    public async Task RequestEmailChangeAsync(RequestEmailChangeDto dto, CancellationToken cancellationToken = default)
    {
        var user = await db.Set<User>().SingleOrDefaultAsync(x => x.Id == currentUser.UserId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy tài khoản.");

        // Phiên bị chiếm (máy quên đăng xuất, token lộ) không đủ để đổi email: phải biết mật khẩu
        if (!PasswordHashing.Verify(dto.CurrentPassword, user.HashedPassword))
            throw new BadRequestException("Mật khẩu hiện tại không đúng.");

        var newEmail = dto.NewEmail.Trim();
        if (string.Equals(newEmail, user.Email, StringComparison.OrdinalIgnoreCase))
            throw new BadRequestException("Email mới phải khác email hiện tại.");

        if (await db.Set<User>().AnyAsync(x => x.Id != user.Id && x.Email == newEmail, cancellationToken))
            throw new ConflictException("Email đã được sử dụng.");

        user.PendingEmail = newEmail;
        user.UpdatedAt = Now;
        await db.SaveChangesAsync(cancellationToken);

        var confirm = await IssueTokenAsync(user.Id, UserTokenPurpose.EmailChange, TimeSpan.FromHours(_email.EmailVerificationHours), cancellationToken);
        var cancel = await IssueTokenAsync(user.Id, UserTokenPurpose.EmailChangeCancel, TimeSpan.FromDays(7), cancellationToken);

        var confirmLink = Link("confirm-email-change", confirm);
        await SendSafelyAsync(newEmail, "Xác nhận đổi email",
            $"<p>Xin chào {WebUtility.HtmlEncode(user.UserName)},</p><p>Bấm vào liên kết sau để dùng email này cho tài khoản (hiệu lực {_email.EmailVerificationHours} giờ): <a href=\"{confirmLink}\">{confirmLink}</a></p>",
            cancellationToken);

        var cancelLink = Link("cancel-email-change", cancel);
        await SendSafelyAsync(user.Email, "Yêu cầu đổi email tài khoản",
            $"<p>Xin chào {WebUtility.HtmlEncode(user.UserName)},</p><p>Có yêu cầu đổi email tài khoản sang <b>{WebUtility.HtmlEncode(newEmail)}</b>.</p><p>Nếu không phải bạn, bấm để hủy và đăng xuất mọi thiết bị: <a href=\"{cancelLink}\">{cancelLink}</a>, rồi đổi mật khẩu.</p>",
            cancellationToken);
    }

    // A. Bước 2: chủ email mới bấm link → Email đổi, email đã xác thực, đăng xuất các phiên cũ, báo email cũ
    public async Task ConfirmEmailChangeAsync(string token, CancellationToken cancellationToken = default)
    {
        var userId = await ConsumeTokenAsync(token, UserTokenPurpose.EmailChange, cancellationToken)
            ?? throw new BadRequestException("Liên kết đổi email không hợp lệ hoặc đã hết hạn.");

        var user = await db.Set<User>().SingleAsync(x => x.Id == userId, cancellationToken);
        if (string.IsNullOrWhiteSpace(user.PendingEmail))
            throw new BadRequestException("Không có yêu cầu đổi email nào đang chờ.");

        var oldEmail = user.Email;
        var newEmail = user.PendingEmail;
        if (await db.Set<User>().AnyAsync(x => x.Id != user.Id && x.Email == newEmail, cancellationToken))
            throw new ConflictException("Email đã được sử dụng.");

        user.Email = newEmail;
        user.PendingEmail = null;
        user.EmailConfirmedAt = Now;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.UpdatedAt = Now;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            // Tài khoản khác vừa lấy email này giữa lúc kiểm tra và lưu (unique index trên Email)
            throw new ConflictException("Email đã được sử dụng.");
        }
        SecurityStampValidator.Evict(cache, user.Id);
        await ExpireTokensAsync(user.Id, UserTokenPurpose.EmailChangeCancel, cancellationToken);

        await SendSafelyAsync(oldEmail, "Email tài khoản đã được đổi",
            $"<p>Email tài khoản <b>{WebUtility.HtmlEncode(user.UserName)}</b> đã được đổi sang {WebUtility.HtmlEncode(newEmail)}. Nếu không phải bạn, hãy liên hệ shop ngay.</p>",
            cancellationToken);
    }

    // A. Chủ email cũ hủy (không phải mình yêu cầu): bỏ email chờ, vô hiệu link xác nhận, đăng xuất mọi phiên
    public async Task CancelEmailChangeAsync(string token, CancellationToken cancellationToken = default)
    {
        var userId = await ConsumeTokenAsync(token, UserTokenPurpose.EmailChangeCancel, cancellationToken)
            ?? throw new BadRequestException("Liên kết hủy không hợp lệ hoặc đã hết hạn.");

        var user = await db.Set<User>().SingleAsync(x => x.Id == userId, cancellationToken);
        user.PendingEmail = null;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.UpdatedAt = Now;
        await db.SaveChangesAsync(cancellationToken);
        SecurityStampValidator.Evict(cache, user.Id);
        await ExpireTokensAsync(user.Id, UserTokenPurpose.EmailChange, cancellationToken);
    }

    private string Link(string page, string rawToken) =>
        $"{_email.FrontendBaseUrl.TrimEnd('/')}/{page}?token={WebUtility.UrlEncode(rawToken)}";

    // B. Báo chủ tài khoản mỗi khi mật khẩu đổi (đổi chủ động hoặc đặt lại)
    private Task SendPasswordChangedNoticeAsync(User user, CancellationToken cancellationToken) =>
        SendSafelyAsync(user.Email, "Mật khẩu tài khoản vừa được đổi",
            $"<p>Mật khẩu tài khoản <b>{WebUtility.HtmlEncode(user.UserName)}</b> vừa được đổi lúc {Now:HH:mm dd/MM/yyyy} (UTC). Mọi thiết bị đã bị đăng xuất.</p><p>Nếu không phải bạn, hãy dùng \"Quên mật khẩu\" để lấy lại tài khoản ngay.</p>",
            cancellationToken);

    private async Task ExpireTokensAsync(int userId, UserTokenPurpose purpose, CancellationToken cancellationToken)
    {
        var now = Now;
        await db.Set<UserToken>()
            .Where(x => x.UserId == userId && x.Purpose == purpose && x.UsedAt == null && x.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiresAt, now), cancellationToken);
    }

    private void SetPassword(User user, string newPassword)
    {
        user.HashedPassword = PasswordHashing.Hash(newPassword);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.UpdatedAt = Now;
    }

    // Token mới vô hiệu các token chưa dùng cùng mục đích (link cũ trong hộp thư không còn tác dụng)
    private async Task<string> IssueTokenAsync(int userId, UserTokenPurpose purpose, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        await ExpireTokensAsync(userId, purpose, cancellationToken);
        var now = Now;

        var (raw, hash) = AccountTokens.Generate();
        db.Set<UserToken>().Add(new UserToken
        {
            UserId = userId,
            Purpose = purpose,
            TokenHash = hash,
            CreatedAt = now,
            ExpiresAt = now.Add(lifetime)
        });
        await db.SaveChangesAsync(cancellationToken);
        return raw;
    }

    // Dùng token đúng một lần: UPDATE ... WHERE UsedAt IS NULL AND còn hạn → chỉ 1 request được affected = 1
    private async Task<int?> ConsumeTokenAsync(string? raw, UserTokenPurpose purpose, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var hash = AccountTokens.Hash(raw.Trim());
        var now = Now;
        var token = await db.Set<UserToken>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.TokenHash == hash && x.Purpose == purpose, cancellationToken);
        if (token == null)
            return null;

        var consumed = await db.Set<UserToken>()
            .Where(x => x.Id == token.Id && x.UsedAt == null && x.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UsedAt, now), cancellationToken);

        return consumed == 1 ? token.UserId : null;
    }

    private async Task SendSafelyAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        try
        {
            await emailSender.SendAsync(to, subject, body, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Token đã lưu; khách yêu cầu gửi lại được. Không log nội dung (chứa token).
            logger.LogError(ex, "Gửi email '{Subject}' thất bại.", subject);
        }
    }
}

public class ChangePasswordDto
{
    [Required]
    public string CurrentPassword { get; set; } = null!;

    [Required]
    [StringLength(100, MinimumLength = 7, ErrorMessage = "Mật khẩu phải có ít nhất 7 ký tự")]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.Message)]
    public string NewPassword { get; set; } = null!;
}

public class ForgotPasswordDto
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = null!;
}

public class ResetPasswordDto
{
    [Required]
    public string Token { get; set; } = null!;

    [Required]
    [StringLength(100, MinimumLength = 7, ErrorMessage = "Mật khẩu phải có ít nhất 7 ký tự")]
    [RegularExpression(PasswordRules.Pattern, ErrorMessage = PasswordRules.Message)]
    public string NewPassword { get; set; } = null!;
}

public class RequestEmailChangeDto
{
    [Required]
    public string CurrentPassword { get; set; } = null!;

    [Required]
    [EmailAddress]
    [StringLength(100)]
    public string NewEmail { get; set; } = null!;
}

public class VerifyEmailDto
{
    [Required]
    public string Token { get; set; } = null!;
}

// Cùng quy tắc mật khẩu với đăng ký (RegisterRequestDto)
public static class PasswordRules
{
    public const string Pattern = @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).+$";
    public const string Message = "Mật khẩu phải chứa chữ thường, chữ số, ít nhất 1 ký tự in hoa và 1 ký tự đặc biệt.";
}
