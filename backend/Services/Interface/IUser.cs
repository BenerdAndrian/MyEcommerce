using Microsoft.AspNetCore.Mvc;

public interface IUserService
{
    Task<List<UserResponseDto>> GetUsers();
    Task<UserResponseDto> GetUserById(int id);
    // Task<UserResponseDto> GetMe();
    Task DeleteUserById(int id);
    Task<UserResponseDto> UpdateUserById(int id, UpdateUserDto updateUserDto );

}