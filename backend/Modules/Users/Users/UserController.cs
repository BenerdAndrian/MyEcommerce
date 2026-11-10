using System.Security.Claims;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class UserController : ControllerBase
{
    private readonly IUserService _userService;
    private readonly IAccountStatusService _accountStatusService;

    public UserController(IUserService userService, IAccountStatusService accountStatusService)
    {
        _userService = userService;
        _accountStatusService = accountStatusService;
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    // Phân trang (s15): { items, totalItems, currentPage, pageSize, totalPages }
    [ProducesResponseType<PagedResult<UserResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUsers([FromQuery] UserQueryDto request)
    {
        return Ok(await _userService.GetUsers(request));
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{id}")]
    [ProducesResponseType<UserResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUserById(int id)
    {
        var user = await _userService.GetUserById(id);
        return Ok(user);
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<UserResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMe()
    {
        var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var user = await _userService.GetUserById(userId);
        return Ok(user);
    }

    // Khách (và nhân viên) tự sửa hồ sơ của mình
    [Authorize]
    [HttpPatch("me")]
    [ProducesResponseType<UserResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateMe(UpdateMyProfileDto dto) => Ok(await _userService.UpdateMyProfileAsync(dto));

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id}")]

    // s15c: xóa = đóng tài khoản (ẩn danh dữ liệu cá nhân, giữ đơn hàng); 409 kèm lý do khi còn việc dở
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteUserById(int id, CancellationToken cancellationToken)
    {
        await _accountStatusService.CloseAccountAsync(id, cancellationToken);
        return NoContent();
    }

    // Khóa / mở khóa tài khoản (s15c, Admin): khóa cần lý do; JWT của tài khoản bị từ chối ngay
    [Authorize(Roles = "Admin")]
    [HttpPatch("{id:int}/lock")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LockUser(int id, LockAccountDto dto, CancellationToken cancellationToken)
    {
        await _accountStatusService.LockAsync(id, new ReasonInput(dto.ReasonTemplateId, dto.Reason), cancellationToken);
        return NoContent();
    }

    [Authorize(Roles = "Admin")]
    [HttpPatch("{id:int}/unlock")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UnlockUser(int id, CancellationToken cancellationToken)
    {
        await _accountStatusService.UnlockAsync(id, cancellationToken);
        return NoContent();
    }

    [Authorize(Roles = "Admin,Customer")]
    [HttpPut("{id}")]

    [ProducesResponseType<UserResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateUserById(int id, UpdateUserDto dto)
    {
        var user = await _userService.UpdateUserById(id, dto);
        return Ok(user);
    }


   
}