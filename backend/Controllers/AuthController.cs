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
    [HttpPost("login")]
    
    public async Task<IActionResult> Login(LoginRequestDto loginRequestDto)
    {
        System.Console.WriteLine("loginnn");
        var token = await _authService.LoginAsync(loginRequestDto);
        return Ok(new { accessToken = token });
    }
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequestDto registerRequestDto)
    {
        var user = await _authService.RegisterAsync(registerRequestDto);
        return Ok(user);
    }
}