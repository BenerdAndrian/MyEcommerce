using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{

    private readonly IAuthService _authService;
    private readonly IAccountService _accountService;
    private readonly IAccountDeletionService _accountDeletionService;
    public AuthController(IAuthService authService, IAccountService accountService, IAccountDeletionService accountDeletionService)
    {
        _authService = authService;
        _accountService = accountService;
        _accountDeletionService = accountDeletionService;
    }

    // Yêu cầu xóa tài khoản của chính mình (s15u): cần mật khẩu, lý do không bắt buộc (mẫu: GET api/Auth/deletion-reasons).
    // Mọi phiên đăng xuất ngay; tài khoản bị xóa sau thời gian chờ (Accounts.DeletionGraceDays) nếu không còn việc dở;
    // đăng nhập lại trước đó = hủy. Thời gian chờ 0 → xóa ngay (409 kèm lý do khi còn việc dở). Dữ liệu cá nhân bị xóa,
    // đơn hàng giữ lại.
    [Authorize]
    [HttpPost("delete-account")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<AccountDeletionStatusDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteAccount(AccountDeletionRequestDto dto, CancellationToken cancellationToken) =>
        Ok(await _accountDeletionService.RequestAsync(dto, cancellationToken));

    // ===== Tự phục vụ tài khoản (s15) =====

    // Đổi mật khẩu khi đã đăng nhập; mọi phiên (JWT) cũ hết hiệu lực → đăng nhập lại
    [Authorize]
    [HttpPost("change-password")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ChangePassword(ChangePasswordDto dto, CancellationToken cancellationToken)
    {
        await _accountService.ChangePasswordAsync(dto, cancellationToken);
        return NoContent();
    }

    // Luôn 202 dù email có tồn tại hay không (không dò được tài khoản); link đặt lại gửi qua email
    [HttpPost("forgot-password")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordDto dto, CancellationToken cancellationToken)
    {
        await _accountService.RequestPasswordResetAsync(dto.Email, cancellationToken);
        return Accepted();
    }

    [HttpPost("reset-password")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetPassword(ResetPasswordDto dto, CancellationToken cancellationToken)
    {
        await _accountService.ResetPasswordAsync(dto, cancellationToken);
        return NoContent();
    }

    [HttpPost("verify-email")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> VerifyEmail(VerifyEmailDto dto, CancellationToken cancellationToken)
    {
        await _accountService.VerifyEmailAsync(dto.Token, cancellationToken);
        return NoContent();
    }

    // Đổi email (A): bước 1 cần đăng nhập + mật khẩu; email mới chỉ có hiệu lực sau khi bấm link trong email mới
    [Authorize]
    [HttpPost("change-email")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> RequestEmailChange(RequestEmailChangeDto dto, CancellationToken cancellationToken)
    {
        await _accountService.RequestEmailChangeAsync(dto, cancellationToken);
        return Accepted();
    }

    // Link trong email mới (có thể mở trên thiết bị chưa đăng nhập)
    [HttpPost("confirm-email-change")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ConfirmEmailChange(VerifyEmailDto dto, CancellationToken cancellationToken)
    {
        await _accountService.ConfirmEmailChangeAsync(dto.Token, cancellationToken);
        return NoContent();
    }

    // Link trong email cũ: "không phải tôi" → hủy + đăng xuất mọi phiên
    [HttpPost("cancel-email-change")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> CancelEmailChange(VerifyEmailDto dto, CancellationToken cancellationToken)
    {
        await _accountService.CancelEmailChangeAsync(dto.Token, cancellationToken);
        return NoContent();
    }

    [Authorize]
    [HttpPost("resend-verification")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ResendVerification([FromServices] ICurrentUserService currentUser, CancellationToken cancellationToken)
    {
        await _accountService.SendEmailVerificationAsync(currentUser.UserId, cancellationToken);
        return Accepted();
    }
    [Authorize]
    [HttpGet("debug")]
    [ProducesResponseType<List<ClaimDto>>(StatusCodes.Status200OK)]
    public IActionResult Debug()
    {
        return Ok(User.Claims.Select(c => new ClaimDto(c.Type, c.Value)).ToList());
    }

    // [HttpPost("admin/CreateAccount")]
    // public async Task<IActionResult> CreateAccountForAdmin(AdminRegisterRequestDto AdminregisterRequestDto)
    // {

    //     var token = await _authService.CreateAccountForAdmin(registerRequestDto);
    //     return Ok(new { accessToken = token });
    // }

    [HttpPost("login")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]

    [ProducesResponseType<LoginResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(LoginRequestDto loginRequestDto)
    {
        var token = await _authService.LoginAsync(loginRequestDto);
        return Ok(token);
    }

    // Gia hạn phiên: không cần access token (đã hết hạn là chuyện bình thường). Không dùng giới hạn theo IP của nhóm Auth:
    // mọi request đi qua BFF cùng một IP; token 256 bit ngẫu nhiên nên không dò được.
    [HttpPost("refresh")]
    [ProducesResponseType<LoginResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(RefreshSessionRequestDto dto, CancellationToken cancellationToken) =>
        Ok(await _authService.RefreshAsync(dto.RefreshToken, cancellationToken));

    // Đăng xuất: thu hồi refresh token của phiên (access token còn sống tới khi hết hạn ngắn)
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(RefreshSessionRequestDto dto, CancellationToken cancellationToken)
    {
        await _authService.LogoutAsync(dto.RefreshToken, cancellationToken);
        return NoContent();
    }

    [HttpPost("register")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<RegisterResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Register(RegisterRequestDto registerRequestDto)
    {
        var user = await _authService.RegisterAsync(registerRequestDto);
        return Ok(user);
    }
}

// Claim trong token của người gọi (endpoint debug)
public sealed record ClaimDto(string Type, string Value);
