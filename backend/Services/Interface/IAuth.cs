public interface IAuthService
{
     Task<LoginResponseDto> LoginAsync(LoginRequestDto loginRequestDto);
     Task<RegisterResponseDto>RegisterAsync(RegisterRequestDto registerRequestDto);

}