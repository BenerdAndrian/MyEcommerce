public interface IAuthService
{
     //public (mặc định)
     Task<LoginResponseDto> LoginAsync(LoginRequestDto loginRequestDto);
     // s15v T3: cấp token cho tài khoản đã xác thực bằng cách khác (đăng nhập SĐT + OTP) — một chỗ dựng claim / hạn token với đăng nhập mật khẩu
     Task<LoginResponseDto> IssueTokenAsync(es.User user);
     Task<RegisterResponseDto>RegisterAsync(RegisterRequestDto registerRequestDto);

}