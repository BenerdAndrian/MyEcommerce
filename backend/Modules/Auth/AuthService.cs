using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

public class AuthService : IAuthService
{
    private readonly IAuthRepository _authRepository;
    private readonly IUserRepository _userRepository;
    private readonly JwtSettings _jwtSettings;
    private readonly IRoleRepository _roleRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IUserRoleService _userRoleService;
    private readonly IAccountService _accountService;
    private readonly IAccountDeletionService _accountDeletionService;
    private readonly TimeProvider _timeProvider;
    private readonly IRefreshTokenService _refreshTokens;

    public AuthService(IRoleRepository roleRepository, IAuthRepository authRepository, IUserRepository userRepository,
        IOptions<JwtSettings> jwtOptions, IUnitOfWork unitOfWork, IUserRoleService userRoleService, IAccountService accountService,
        IAccountDeletionService accountDeletionService, TimeProvider timeProvider, IRefreshTokenService refreshTokens)
    {
        _refreshTokens = refreshTokens;
        _timeProvider = timeProvider;
        _accountDeletionService = accountDeletionService;
        _accountService = accountService;
        _userRoleService = userRoleService;
        _userRepository = userRepository;
        _authRepository = authRepository;
        _jwtSettings = jwtOptions.Value;
        _roleRepository = roleRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<RegisterResponseDto> RegisterAsync(RegisterRequestDto registerRequestDto)
    {
        var existedEmail = await _authRepository.GetUserByEmailAsync(registerRequestDto.Email);
        if (existedEmail != null)
            throw new ConflictException("Email đã được sử dụng.");

        var existedUsername = await _authRepository.GetUserByUsernameAsync(registerRequestDto.Username);
        if (existedUsername != null)
            throw new ConflictException("Tên đăng nhập đã tồn tại.");
            
        var HashedPassword = PasswordHashing.Hash(registerRequestDto.Password);

        // Đăng ký công khai luôn là Customer. Trước đây gán RoleID = 1 = Admin
        // (theo seed Role), tức ai đăng ký cũng thành admin.
        var customerRole =
            (await _roleRepository.GetAllAsync(q => q.Where(x => x.RoleName == "Customer")))
            .FirstOrDefault()
            ?? throw new InvalidOperationException("Chưa cấu hình role Customer.");

        var user = new User
        {
            UserName = registerRequestDto.Username,
            Email = registerRequestDto.Email,
            HashedPassword = HashedPassword,
            RoleID = customerRole.Id,
            // Không có interceptor gán thời điểm tạo: thiếu dòng này hồ sơ hiện "thành viên từ 0001-01-01"
            CreatedAt = _timeProvider.GetUtcNow().UtcDateTime,
        };

        await _userRepository.AddAsync(user);
        await _unitOfWork.SaveChangesAsync();

        // Vai trò chính cũng nằm trong UserRoles (danh sách role đầy đủ)
        await _userRoleService.EnsurePrimaryRoleRowAsync(user);
        await _unitOfWork.SaveChangesAsync();

        // Email xác thực gửi sau khi tài khoản đã lưu; lỗi gửi không làm hỏng đăng ký (gửi lại: resend-verification)
        await _accountService.SendEmailVerificationAsync(user.Id);

        return new RegisterResponseDto
        {
            Id = user.Id,
            Username = user.UserName,
            Email = user.Email
        };
    }

    public async Task<LoginResponseDto> LoginAsync(LoginRequestDto loginRequestDto)
    {
        var user = await _authRepository.GetUserByUsernameAsync(loginRequestDto.Username);
        // Sai username và sai mật khẩu trả cùng 1 lỗi 401 (không lộ username nào tồn tại)
        if (user == null || AccountStatusRules.IsDeleted(user) || !PasswordHashing.Verify(loginRequestDto.Password, user.HashedPassword))
        {
            throw new UnauthorizedException("Invalid username or password.");
        }
        return await IssueTokenAsync(user);
    }

    public async Task<LoginResponseDto> IssueTokenAsync(User user)
    {
        // Khóa (s15c): báo lý do sau khi mật khẩu đúng (người không biết mật khẩu không dò được tài khoản bị khóa)
        if (AccountStatusRules.IsLocked(user))
            throw new ForbiddenException(AccountStatusRules.LockedMessage(user.LockReason));
        // s15u: đăng nhập trong thời gian chờ xóa = khách quay lại → hủy yêu cầu xóa tài khoản
        var deletionCancelled = await _accountDeletionService.CancelOnLoginAsync(user);
        var response = await CreateAccessTokenAsync(user);
        var refresh = await _refreshTokens.IssueAsync(user.Id, user.SecurityStamp);
        (response.RefreshToken, response.RefreshExpiresAt, response.DeletionRequestCancelled) = (refresh.Token, refresh.ExpiresAt, deletionCancelled);
        return response;
    }

    public async Task<LoginResponseDto> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        var rotated = await _refreshTokens.RotateAsync(refreshToken, cancellationToken)
            ?? throw new UnauthorizedException(SessionExpiredMessage);
        var user = await _userRepository.GetByIdAsync(rotated.UserId);
        // Tài khoản bị xóa / đã đổi mật khẩu (stamp khác lúc cấp) → không gia hạn, thu hồi luôn phiên này
        if (user == null || AccountStatusRules.IsDeleted(user) || !string.Equals(user.SecurityStamp ?? "", rotated.SecurityStamp, StringComparison.Ordinal))
        {
            await _refreshTokens.RevokeFamilyAsync(rotated.Next.Token, cancellationToken);
            throw new UnauthorizedException(SessionExpiredMessage);
        }
        if (AccountStatusRules.IsLocked(user))
        {
            await _refreshTokens.RevokeFamilyAsync(rotated.Next.Token, cancellationToken);
            throw new ForbiddenException(AccountStatusRules.LockedMessage(user.LockReason));
        }
        var response = await CreateAccessTokenAsync(user);
        (response.RefreshToken, response.RefreshExpiresAt) = (rotated.Next.Token, rotated.Next.ExpiresAt);
        return response;
    }

    public Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken = default) =>
        _refreshTokens.RevokeFamilyAsync(refreshToken, cancellationToken);

    private const string SessionExpiredMessage = "Phiên đăng nhập đã hết hạn, vui lòng đăng nhập lại.";

    // Một chỗ dựng access token (claim + hạn) cho đăng nhập và gia hạn phiên
    private async Task<LoginResponseDto> CreateAccessTokenAsync(User user)
    {
        // Một claim cho mỗi role hiệu lực (vai trò chính + UserRoles), vd. Admin + Warehouse
        var roleNames = await _userRoleService.GetRoleNamesAsync(user.Id);
        if (roleNames.Count == 0) throw new NotFoundException("không tìm thấy role của user");
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(ClaimTypes.Email, user.Email ?? ""),
            // Đổi mật khẩu → stamp đổi → token này bị từ chối (SecurityStampValidator)
            new Claim(SecurityStampValidator.ClaimType, user.SecurityStamp ?? "")
        };
        claims.AddRange(roleNames.Select(roleName => new Claim(ClaimTypes.Role, roleName)));
        
        var keyBytes = Encoding.UTF8.GetBytes(_jwtSettings.Key);
        if (keyBytes.Length < 32)
        {
            throw new InvalidOperationException("độ dài secret key chưa đủ 32 byte (256bit).");
        }
        var key = new SymmetricSecurityKey(keyBytes);
        var credentials = new SigningCredentials(
            key,
            SecurityAlgorithms.HmacSha256);

        // Hạn access token theo cấu hình Jwt:ExpireMinutes (trước cố định 1 giờ, bỏ qua cấu hình); hết hạn thì BFF gia hạn bằng refresh token
        var expires = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(_jwtSettings.ExpireMinutes > 0 ? _jwtSettings.ExpireMinutes : 60);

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