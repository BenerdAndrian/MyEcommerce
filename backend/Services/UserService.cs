using System.Security.Claims;
using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

public class UserService : IUserService
{
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    public UserService(IUserRepository userRepository,IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<List<UserResponseDto>> GetUsers()
    {
        var users = await _userRepository.GetAllAsync();

        List<UserResponseDto> userList = users.Select
        (
            u => new UserResponseDto
            {
                UserID = u.UserID,
                UserName = u.UserName,
                Email = u.Email,
                RoleID = u.RoleID
            }).ToList();

        return userList;
    }

    public async Task<UserResponseDto> GetUserById(int id)
    {
        var user = await _userRepository.GetByIDAsync(id);
        if (user == null) throw new NotFoundException("Không tìm thấy thông tin user");
        return new UserResponseDto
        {
            UserID = user.UserID,
            UserName = user.UserName,
            Email = user.Email,
            RoleID = user.RoleID
        };
    }

    public async Task DeleteUserById(int id)
    {
        var user = await _userRepository.GetByIDAsync(id);
        if(user == null) throw new NotFoundException("không tìm thấy người dùng này.");
        await _userRepository.DeleteByIdAsync(id);
    }

     public async Task<UserResponseDto> UpdateUserById(int id, UpdateUserDto updateUserDto)
    {
        var user = await _userRepository.GetByIDAsync(id);
        if(user == null) throw new NotFoundException("Không tìm thấy user.");
        //mapping
        var updateData = new User
        {
            UserName = updateUserDto.UserName,
            Email = updateUserDto.Email,
            RoleID = updateUserDto.RoleID
        };
        await _userRepository.UpdateAsync(updateData);
        await _unitOfWork.SaveChangesAsync();
        return new UserResponseDto
        {
            UserID = user.UserID,
            UserName = user.UserName,
            Email = user.Email,
            RoleID = user.RoleID
        };
    }
   
}