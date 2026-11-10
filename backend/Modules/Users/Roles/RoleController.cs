using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class RoleController : ControllerBase
{
    private readonly IRoleService _roleService;

    public RoleController(IRoleService roleService)
    {
        _roleService = roleService;
    }

    [Authorize(Roles = "Admin")]
    [HttpGet]
    [ProducesResponseType<List<RoleResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRoles()
    {
        var roles = await _roleService.GetRoles();
        return Ok(roles);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{id}")]
    [ProducesResponseType<RoleResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRoleById(int id)
    {
        var role = await _roleService.GetRoleById(id);
        return Ok(role);
    }
}