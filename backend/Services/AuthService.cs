using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

public class AuthService : IAuthService
{
    private readonly AuthRepository _authRepository;
    private readonly JwtSettings _jwtSettings;

    public AuthService(AuthRepository authRepository,
        IOptions<JwtSettings> jwtOptions)
    {
        _authRepository = authRepository;
        _jwtSettings = jwtOptions.Value;
    }

    public async Task<RegisterResponseDto> RegisterAsync(RegisterRequestDto registerRequestDto)
    {
        var existedEmail = await _authRepository.GetUserByEmailAsync(registerRequestDto.Email);
        if (existedEmail != null)
            throw new ConflictException("Email đã được sử dụng.");

        var existedUsername = await _authRepository.GetUserByUsernameAsync(registerRequestDto.Username);
        if (existedUsername != null)
            throw new ConflictException("Tên đăng nhập đã tồn tại.");

        var HashedPassword = BCrypt.Net.BCrypt.HashPassword(registerRequestDto.Password);
        var user = new User
        {
            UserName = registerRequestDto.Username,
            Email = registerRequestDto.Email,
            HashedPassword = HashedPassword,
        };
        await _authRepository.AddAsync(user);
        return new RegisterResponseDto
        {
            Id = user.UserID,
            Username = user.UserName,
            Email = user.Email
        };
    }

    public async Task<LoginResponseDto> LoginAsync(LoginRequestDto loginRequestDto)
    {
        var user = await _authRepository.GetUserByUsernameAsync(loginRequestDto.Username);
        if (user == null) throw new NotFoundException("Khong tim thay user");
        bool ok = BCrypt.Net.BCrypt.Verify(
            loginRequestDto.Password,
            user.HashedPassword);
        if (!ok)
        {
            throw new UnauthorizedException("Invalid username or password.");
        }
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.UserID.ToString()),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(ClaimTypes.Email,user.Email),
            new Claim(ClaimTypes.Role, user.role.RoleName)
        };
        var key = new SymmetricSecurityKey(
        Encoding.UTF8.GetBytes(_jwtSettings.Key));

        var credentials = new SigningCredentials(
            key,
            SecurityAlgorithms.HmacSha256);

        var expires = DateTime.UtcNow.AddHours(1);

        var token = new JwtSecurityToken(
            issuer: _jwtSettings.Issuer,
            audience: _jwtSettings.Audience,
            claims: claims,
            expires: expires,
            signingCredentials: credentials);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        return new LoginResponseDto
        {
            AccessToken = accessToken,
            ExpiresAt = expires
        };
    }
}