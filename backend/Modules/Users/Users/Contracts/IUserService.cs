using Microsoft.AspNetCore.Mvc;

public interface IUserService
{
    Task<PagedResult<UserResponseDto>> GetUsers(UserQueryDto request);
    Task<UserResponseDto> GetUserById(int id);
    // Người đang đăng nhập tự sửa hồ sơ (hiện chỉ họ tên) → hồ sơ mới
    Task<UserResponseDto> UpdateMyProfileAsync(UpdateMyProfileDto dto);
    // Task<UserResponseDto> GetMe();
    
    Task<UserResponseDto> UpdateUserById(int id, UpdateUserDto updateUserDto );

}