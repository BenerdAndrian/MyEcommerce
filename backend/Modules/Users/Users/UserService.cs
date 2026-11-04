using System.Security.Claims;
using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

public class UserService : IUserService
{
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUserService _currentUserService;
    private readonly IAuthRepository _authRepository;
    private readonly IUserRoleService _userRoleService;
    private readonly TimeProvider _timeProvider;
    public UserService(
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        ICurrentUserService currentUserService,
        IAuthRepository authRepository,
        IUserRoleService userRoleService,
        TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _userRoleService = userRoleService;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
        _authRepository = authRepository;
    }

    public async Task<PagedResult<UserResponseDto>> GetUsers(UserQueryDto request) =>
        await _userRepository.QueryUsersAsync(request);

    // Trước đây tự dựng DTO và bỏ sót EmailConfirmedAt, CreatedAt, vai trò…; nay dùng chung phép chiếu với danh sách
    public async Task<UserResponseDto> GetUserById(int id) =>
        await _userRepository.GetUserResponseAsync(id)
            ?? throw new NotFoundException("Không tìm thấy thông tin user");

    public async Task<UserResponseDto> UpdateMyProfileAsync(UpdateMyProfileDto dto)
    {
        var user = await _userRepository.GetByIdAsync(_currentUserService.UserId);
        if (user == null || AccountStatusRules.IsDeleted(user)) throw new NotFoundException("Không tìm thấy tài khoản.");

        user.FullName = CustomerNameRules.Normalize(dto.FullName);
        user.UpdatedAt = _timeProvider.GetUtcNow().UtcDateTime;
        await _unitOfWork.SaveChangesAsync();
        return await GetUserById(user.Id);
    }

     public async Task<UserResponseDto> UpdateUserById(int id, UpdateUserDto updateUserDto)
    {
        var user = await _userRepository.GetByIdAsync(id);
        // Tài khoản đã đóng không sửa được (dữ liệu đã ẩn danh)
        if(user == null || AccountStatusRules.IsDeleted(user)) throw new NotFoundException("Không tìm thấy user.");

        // Trước đây Customer sửa được user bất kỳ và tự đổi RoleID (lên Admin).
        // Customer chỉ sửa chính mình và không đổi được role; chỉ Admin đổi role.
        var isAdmin = _currentUserService.IsInRole("Admin");

        if (!isAdmin && user.Id != _currentUserService.UserId)
            throw new ForbiddenException("Bạn chỉ được sửa thông tin của chính mình.");

        if (!isAdmin && updateUserDto.RoleID != user.RoleID)
            throw new ForbiddenException("Bạn không có quyền đổi vai trò tài khoản.");

        var sameEmail = await _authRepository.GetUserByEmailAsync(updateUserDto.Email);
        if (sameEmail != null && sameEmail.Id != user.Id)
            throw new ConflictException("Email đã được sử dụng.");

        var sameUserName = await _authRepository.GetUserByUsernameAsync(updateUserDto.UserName);
        if (sameUserName != null && sameUserName.Id != user.Id)
            throw new ConflictException("Tên đăng nhập đã tồn tại.");

        // Đổi email (s15, A): khách phải qua POST api/Auth/change-email (mật khẩu + xác nhận email mới).
        // Admin sửa hộ được (hỗ trợ khách mất email), email mới khi đó chưa xác thực.
        if (!string.Equals(user.Email, updateUserDto.Email, StringComparison.OrdinalIgnoreCase))
        {
            if (!isAdmin)
                throw new BadRequestException("Đổi email qua chức năng Đổi email (cần mật khẩu và xác nhận email mới).");
            user.EmailConfirmedAt = null;
            user.PendingEmail = null;
        }
        user.Email = updateUserDto.Email;
        user.UserName = updateUserDto.UserName;

        if (isAdmin && user.RoleID != updateUserDto.RoleID)
        {
            // Đổi vai trò chính = thay role cũ bằng role mới (không giữ quyền cũ); vai trò bổ sung khác giữ nguyên
            var previousRoleId = user.RoleID;
            user.RoleID = updateUserDto.RoleID;
            await _userRoleService.ReplacePrimaryRoleAsync(user, previousRoleId);
        }
       
        await _unitOfWork.SaveChangesAsync();
        return new UserResponseDto
        {
            UserID = user.Id,
            UserName = user.UserName,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            FullName = user.FullName,
            RoleID = user.RoleID
        };
    }
   
}