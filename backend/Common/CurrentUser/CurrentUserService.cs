using System.Security.Claims;

public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly HubCallerPrincipal _hubCaller;
    public CurrentUserService(IHttpContextAccessor httpContextAccessor, HubCallerPrincipal hubCaller)
    {
        _httpContextAccessor = httpContextAccessor;
        _hubCaller = hubCaller;
    }

    // Request HTTP: user của request. Lời gọi hub SignalR (long polling / websocket): HttpContext không mang user của lần gọi →
    // HubCallerFilter gán Context.User vào HubCallerPrincipal (cùng scope lời gọi)
    private ClaimsPrincipal? User => _hubCaller.User ?? _httpContextAccessor.HttpContext?.User;
    
    public int UserId
    {
        get
        {
            var userId = User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if(String.IsNullOrEmpty(userId)) throw new UnauthorizedAccessException("Chưa đăng nhập.");
            return int.Parse(userId);
        }
    }

     public string Role
    {
        get
        {
            var Role = User?.FindFirstValue(ClaimTypes.Role);
            if(String.IsNullOrEmpty(Role)) throw new UnauthorizedAccessException("Chưa đăng nhập.");
            return Role;
        }
    }

    public IReadOnlyCollection<string> Roles =>
        User?.FindAll(ClaimTypes.Role).Select(x => x.Value).Distinct().ToList()
        ?? new List<string>();

    public bool IsInRole(string role) =>
        User?.IsInRole(role) ?? false;
}

// Realtime: người gọi hub cho lời gọi hiện tại (scoped theo lời gọi hub; null ngoài hub)
public sealed class HubCallerPrincipal
{
    public ClaimsPrincipal? User { get; set; }
}

// Bộ lọc hub toàn cục: mỗi lời gọi method hub → gán Context.User cho CurrentUserService (kiểm quyền trong hub dùng đúng người gọi)
public sealed class HubCallerFilter : Microsoft.AspNetCore.SignalR.IHubFilter
{
    public ValueTask<object?> InvokeMethodAsync(Microsoft.AspNetCore.SignalR.HubInvocationContext invocationContext,
        Func<Microsoft.AspNetCore.SignalR.HubInvocationContext, ValueTask<object?>> next)
    {
        invocationContext.ServiceProvider.GetRequiredService<HubCallerPrincipal>().User = invocationContext.Context.User;
        return next(invocationContext);
    }
}
