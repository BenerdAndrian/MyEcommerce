using System.Security.Claims;
using System.Text.Encodings.Web;
using backend.Tests.Fakes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace backend.Tests.Infrastructure;

// Scheme xác thực chỉ dùng cho AppHarness chế độ HTTP: request mang danh tính TestCurrentUser hiện tại
// (NameIdentifier + một claim Role mỗi vai trò, giống token thật). Anonymous → không xác thực (401 ở [Authorize]).
public sealed class HarnessAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    TestCurrentUser user)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Scheme = "Harness";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (user.Anonymous)
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, user.UserId.ToString()) };
        claims.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme)));
    }
}
