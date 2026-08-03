using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.IdentityModel.Tokens;

public class AuthService : IAuthService
{
    private readonly AuthRepository _authRepository;
    private readonly IConfiguration _configuration;

    public AuthService(AuthRepository authRepository,
        IConfiguration configuration)
    {
        _authRepository = authRepository;
        _configuration = configuration;
    }

    public async Task<RegisterResponseDto> RegisterAsync(RegisterRequestDto registerRequestDto)
    {
        var HashedPassword = BCrypt.Net.BCrypt.HashPassword(registerRequestDto.Password);
        var user = new User
        {
            UserName = registerRequestDto.Username,
            Email = registerRequestDto.Email,
            HashedPassword = HashedPassword,
        };
        await _authRepository.addUser(user);
        return new RegisterResponseDto
        {
            Id = user.UserID,
            Username = user.UserName,
            Email = user.Email
        };
    }

    public async Task<LoginResponseDto> LoginAsync(LoginRequestDto loginRequestDto)
    {
        var user = await _authRepository.getUserByUsername(loginRequestDto.Username);
        if (user == null) throw new UnauthorizedAccessException();
        bool ok = BCrypt.Net.BCrypt.Verify(
            loginRequestDto.Password,
            user.HashedPassword);
        if (!ok)
        {
            throw new UnauthorizedAccessException("Invalid username or password.");
        }
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.UserID.ToString()),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(ClaimTypes.Email,user.Email),
            new Claim(ClaimTypes.Role, user.role.RoleName)
        };
        var key = new SymmetricSecurityKey(
        Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]));

        var credentials = new SigningCredentials(
            key,
            SecurityAlgorithms.HmacSha256);

        var expires = DateTime.UtcNow.AddHours(1);

        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"],
            audience: _configuration["Jwt:Audience"],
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