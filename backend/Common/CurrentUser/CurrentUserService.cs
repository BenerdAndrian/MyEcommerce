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
            if(String.IsNullOrEmpty(userId)) throw new UnauthorizedAccessException("Chưa đăng nhập.");
            return int.Parse(userId);
        }
    }

     public string Role
    {
        get
        {
            var Role = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Role);
            if(String.IsNullOrEmpty(Role)) throw new UnauthorizedAccessException("Chưa đăng nhập.");
            return Role;
        }
    }

    public IReadOnlyCollection<string> Roles =>
        _httpContextAccessor.HttpContext?.User.FindAll(ClaimTypes.Role).Select(x => x.Value).Distinct().ToList()
        ?? new List<string>();

    public bool IsInRole(string role) =>
        _httpContextAccessor.HttpContext?.User.IsInRole(role) ?? false;
}
