using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{

    private readonly IAuthService _authService;
    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }
    [Authorize]
    [HttpGet("debug")]
    public IActionResult Debug()
    {
        return Ok(User.Claims.Select(c => new
        {
            c.Type,
            c.Value
        }));
    }

    // [HttpPost("admin/CreateAccount")]
    // public async Task<IActionResult> CreateAccountForAdmin(AdminRegisterRequestDto AdminregisterRequestDto)
    // {

    //     var token = await _authService.CreateAccountForAdmin(registerRequestDto);
    //     return Ok(new { accessToken = token });
    // }

    [HttpPost("login")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]

    public async Task<IActionResult> Login(LoginRequestDto loginRequestDto)
    {
        var token = await _authService.LoginAsync(loginRequestDto);
        return Ok(token);
    }

    [HttpPost("register")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<IActionResult> Register(RegisterRequestDto registerRequestDto)
    {
        var user = await _authService.RegisterAsync(registerRequestDto);
        return Ok(user);
    }
}