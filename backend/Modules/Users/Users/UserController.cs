using System.Security.Claims;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class UserController : ControllerBase
{
    private readonly IUserService _userService;

    public UserController(IUserService userService)
    {
        _userService = userService;
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    // Phân trang (s15): { items, totalItems, currentPage, pageSize, totalPages }
    public async Task<IActionResult> GetUsers([FromQuery] UserQueryDto request)
    {
        return Ok(await _userService.GetUsers(request));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{id}")]
    public async Task<IActionResult> GetUserById(int id)
    {
        var user = await _userService.GetUserById(id);
        return Ok(user);
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> GetMe()
    {
        var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var user = await _userService.GetUserById(userId);
        return Ok(user);
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id}")]

    public async Task<IActionResult> DeleteUserById(int id)
    {
        await _userService.DeleteUserById(id);
        return Ok("xóa dữ liệu thành công");
    }

    [Authorize(Roles = "Admin,Customer")]
    [HttpPut("{id}")]

    public async Task<IActionResult> UpdateUserById(int id, UpdateUserDto dto)
    {
        var user = await _userService.UpdateUserById(id, dto);
        return Ok(user);
    }


   
}