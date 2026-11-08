public interface IAuthService
{
     //public (mặc định)
     Task<LoginResponseDto> LoginAsync(LoginRequestDto loginRequestDto);
     // s15v T3: cấp token cho tài khoản đã xác thực bằng cách khác (đăng nhập SĐT + OTP) — một chỗ dựng claim / hạn token với đăng nhập mật khẩu
     Task<LoginResponseDto> IssueTokenAsync(es.User user);
     // Gia hạn phiên bằng refresh token (đổi lấy cặp mới); hết hạn / thu hồi / đổi mật khẩu → 401
     Task<LoginResponseDto> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default);
     // Đăng xuất: thu hồi refresh token (cả họ của phiên này)
     Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default);
     Task<RegisterResponseDto>RegisterAsync(RegisterRequestDto registerRequestDto);

}