using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    protected AuthController(IAuthService authService)
    {
        _authService = authService;
    }
    [HttpPost("login")]
    public IActionResult login(LoginRequestDto loginRequestDto)
    {

        var token = await _authService.loginAsync(loginRequestDto);
        return Ok(new { accessToken = token });
    }
}