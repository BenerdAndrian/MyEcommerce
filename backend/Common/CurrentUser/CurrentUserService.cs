using System.Security.Claims;

public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    public CurrentUserService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }
    
    public int UserId
    {
        get
        {
            var userId = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if(String.IsNullOrEmpty(userId)) throw new UnauthorizedAccessException("sdchưa đăng nhập.");
            return int.Parse(userId);
        }
    }

     public string Role
    {
        get
        {
            var Role = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Role);
            if(String.IsNullOrEmpty(Role)) throw new UnauthorizedAccessException("sdchưa đăng nhập.");
            return Role;
        }
    }
}