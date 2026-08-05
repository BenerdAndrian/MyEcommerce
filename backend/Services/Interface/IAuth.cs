public interface IAuthService
{
     //public (mặc định)
     Task<LoginResponseDto> LoginAsync(LoginRequestDto loginRequestDto);
     Task<RegisterResponseDto>RegisterAsync(RegisterRequestDto registerRequestDto);

}