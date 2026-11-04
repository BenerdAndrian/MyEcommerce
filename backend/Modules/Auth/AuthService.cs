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

    public AuthService(IRoleRepository roleRepository, IAuthRepository authRepository, IUserRepository userRepository,
        IOptions<JwtSettings> jwtOptions, IUnitOfWork unitOfWork, IUserRoleService userRoleService, IAccountService accountService,
        IAccountDeletionService accountDeletionService, TimeProvider timeProvider)
    {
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
            AccessToken =accessToken,
            ExpiresAt = expires,
            DeletionRequestCancelled = deletionCancelled
        };
    }
}