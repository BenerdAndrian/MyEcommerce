using ef;
using es;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

// s15v T3 (design/pos.md §8): khách đăng nhập web bằng SĐT + OTP — kể cả tài khoản tạo tại quầy chưa có mật khẩu (T1) → thấy và theo dõi mọi
// đơn của mình (đơn mua tại quầy, đơn đặt hộ). Xin mã luôn trả cùng một câu (không lộ SĐT nào đã có tài khoản); chỉ gửi khi có tài khoản.
public class PhoneOtpRequestDto
{
    public string? Phone { get; set; }
}

public class PhoneLoginDto
{
    public string? Phone { get; set; }
    public string? Code { get; set; }
}

public interface IPhoneLoginService
{
    Task RequestCodeAsync(string? phone, CancellationToken ct = default);
    Task<LoginResponseDto> LoginAsync(PhoneLoginDto dto, CancellationToken ct = default);
    // T4: người đang đăng nhập gắn SĐT của mình (OTP chứng minh giữ SĐT); SĐT đã thuộc tài khoản khác → 409 (không gộp tài khoản tự động)
    Task<DateTime> RequestLinkCodeAsync(string? phone, CancellationToken ct = default);
    Task LinkAsync(PhoneLoginDto dto, CancellationToken ct = default);
}

public sealed class PhoneLoginService(StoreDbContext db, IPhoneOtpService otp, IAuthService auth, ICurrentUserService currentUser, TimeProvider timeProvider)
    : IPhoneLoginService
{
    public async Task<DateTime> RequestLinkCodeAsync(string? phone, CancellationToken ct = default)
    {
        var normalized = PhoneNumberRules.Normalize(phone) ?? throw new BadRequestException("Số điện thoại không hợp lệ.");
        await EnsureFreeAsync(normalized, ct);
        return await otp.SendAsync(normalized, OtpPurpose.LinkPhone, currentUser.UserId, ct);
    }

    public async Task LinkAsync(PhoneLoginDto dto, CancellationToken ct = default)
    {
        var normalized = PhoneNumberRules.Normalize(dto.Phone) ?? throw new BadRequestException("Số điện thoại không hợp lệ.");
        await EnsureFreeAsync(normalized, ct);
        if (!await otp.VerifyAsync(normalized, OtpPurpose.LinkPhone, dto.Code, ct))
            throw new BadRequestException("Mã OTP không đúng hoặc đã hết hạn.");
        var user = await db.Users.SingleAsync(x => x.Id == currentUser.UserId, ct);
        (user.PhoneNumber, user.PhoneVerifiedAt, user.UpdatedAt) = (normalized, timeProvider.GetUtcNow().UtcDateTime, timeProvider.GetUtcNow().UtcDateTime);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            // ⚙️ Hai tài khoản gắn cùng SĐT cùng lúc: index duy nhất chặn bên sau
            throw new ConflictException(TakenMessage);
        }
    }

    private const string TakenMessage = "Số điện thoại đã gắn với một tài khoản khác. Liên hệ shop nếu đó là số của bạn.";

    private async Task EnsureFreeAsync(string phone, CancellationToken ct)
    {
        if (await db.Users.AnyAsync(x => x.PhoneNumber == phone && x.Id != currentUser.UserId, ct))
            throw new ConflictException(TakenMessage);
    }

    public const string RequestedMessage = "Nếu số điện thoại đã đăng ký, mã đăng nhập đã được gửi.";
    private const string InvalidMessage = "Số điện thoại hoặc mã không đúng.";

    public async Task RequestCodeAsync(string? phone, CancellationToken ct = default)
    {
        var normalized = PhoneNumberRules.Normalize(phone) ?? throw new BadRequestException("Số điện thoại không hợp lệ.");
        if (await FindAsync(normalized, ct) == null)
            return;   // cùng phản hồi với SĐT có tài khoản
        try
        {
            await otp.SendAsync(normalized, OtpPurpose.Login, null, ct);
        }
        catch (Exception ex) when (ex is ConflictException or BadRequestException)
        {
            // Gửi quá nhanh / lỗi gửi: cùng phản hồi chung (không để khác biệt lộ ra SĐT nào có tài khoản)
        }
    }

    public async Task<LoginResponseDto> LoginAsync(PhoneLoginDto dto, CancellationToken ct = default)
    {
        var normalized = PhoneNumberRules.Normalize(dto.Phone) ?? throw new UnauthorizedException(InvalidMessage);
        if (!await otp.VerifyAsync(normalized, OtpPurpose.Login, dto.Code, ct))
            throw new UnauthorizedException(InvalidMessage);
        var user = await FindAsync(normalized, ct) ?? throw new UnauthorizedException(InvalidMessage);
        // Đăng nhập bằng OTP = đã chứng minh giữ SĐT
        if (user.PhoneVerifiedAt == null)
        {
            user.PhoneVerifiedAt = timeProvider.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }
        return await auth.IssueTokenAsync(user);
    }

    private Task<User?> FindAsync(string phone, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(x => x.PhoneNumber == phone && x.DeletedAt == null, ct);
}

[ApiController]
[Route("api/Auth/phone")]
public class PhoneLoginController(IPhoneLoginService phoneLogin) : ControllerBase
{
    [HttpPost("otp")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<MessageDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RequestCode(PhoneOtpRequestDto dto, CancellationToken ct)
    {
        await phoneLogin.RequestCodeAsync(dto.Phone, ct);
        return Ok(new MessageDto(PhoneLoginService.RequestedMessage));
    }

    [HttpPost("login")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<LoginResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(PhoneLoginDto dto, CancellationToken ct) => Ok(await phoneLogin.LoginAsync(dto, ct));

    // T4: tài khoản đang đăng nhập gắn SĐT (OTP)
    [Microsoft.AspNetCore.Authorization.Authorize]
    [HttpPost("link/otp")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<OtpSentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RequestLinkCode(PhoneOtpRequestDto dto, CancellationToken ct) =>
        Ok(new OtpSentDto(await phoneLogin.RequestLinkCodeAsync(dto.Phone, ct)));

    [Microsoft.AspNetCore.Authorization.Authorize]
    [HttpPost("link")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Link(PhoneLoginDto dto, CancellationToken ct)
    {
        await phoneLogin.LinkAsync(dto, ct);
        return NoContent();
    }
}
