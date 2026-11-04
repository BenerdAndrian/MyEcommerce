using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Auth;

// s15 (user duyệt): đổi mật khẩu, quên/đặt lại mật khẩu, xác thực email. Token một lần (DB lưu hash),
// đổi mật khẩu làm JWT cũ hết hiệu lực (security stamp), quên mật khẩu không lộ email nào tồn tại.
public class AccountSelfServiceTests
{
    private const int CustomerId = 3;
    private const string CustomerEmail = "minh@gmail.com";
    private const string Password1 = "Old-Pass-1!";
    private const string Password2 = "New-Pass-2!";

    private static IAccountService Account(IServiceProvider sp) => sp.GetRequiredService<IAccountService>();
    private static IAuthService Auth(IServiceProvider sp) => sp.GetRequiredService<IAuthService>();

    private static async Task<string> UserNameAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return (await db.Set<es.User>().AsNoTracking().SingleAsync(x => x.Id == CustomerId)).UserName;
    }

    private static async Task SetPasswordAsync(AppHarness app, string password)
    {
        await using var db = app.CreateDbContext();
        var user = await db.Set<es.User>().SingleAsync(x => x.Id == CustomerId);
        user.HashedPassword = PasswordHashing.Hash(password);
        await db.SaveChangesAsync();
    }

    // Như JwtBearer: đọc claim của token rồi hỏi validator (cache mới mỗi lần = giống instance khác / hết hạn cache)
    private static async Task<bool> TokenStillValidAsync(AppHarness app, string jwt)
    {
        var token = new JwtSecurityTokenHandler().ReadJwtToken(jwt);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(token.Claims, "test"));
        await using var db = app.CreateDbContext();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        return await SecurityStampValidator.IsCurrentAsync(principal, db, cache);
    }

    [Fact]
    public async Task Changing_the_password_needs_the_current_one_and_ends_older_sessions()
    {
        await using var app = new AppHarness();
        await SetPasswordAsync(app, Password1);
        var userName = await UserNameAsync(app);
        var oldJwt = (await app.RunAsync(sp => Auth(sp).LoginAsync(new LoginRequestDto { Username = userName, Password = Password1 }))).AccessToken;
        Assert.True(await TokenStillValidAsync(app, oldJwt));

        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).ChangePasswordAsync(new ChangePasswordDto { CurrentPassword = "sai", NewPassword = Password2 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).ChangePasswordAsync(new ChangePasswordDto { CurrentPassword = Password1, NewPassword = Password1 })));
        await app.RunAsync(sp => Account(sp).ChangePasswordAsync(new ChangePasswordDto { CurrentPassword = Password1, NewPassword = Password2 }));

        await Assert.ThrowsAsync<UnauthorizedException>(() => app.RunAsync(sp => Auth(sp).LoginAsync(new LoginRequestDto { Username = userName, Password = Password1 })));
        var newJwt = (await app.RunAsync(sp => Auth(sp).LoginAsync(new LoginRequestDto { Username = userName, Password = Password2 }))).AccessToken;

        Assert.False(await TokenStillValidAsync(app, oldJwt));   // phiên cũ hết hiệu lực
        Assert.True(await TokenStillValidAsync(app, newJwt));
    }

    [Fact]
    public async Task Password_reset_token_works_once_expires_and_is_replaced_by_a_newer_request()
    {
        await using var app = new AppHarness();
        await SetPasswordAsync(app, Password1);
        var userName = await UserNameAsync(app);
        var oldJwt = (await app.RunAsync(sp => Auth(sp).LoginAsync(new LoginRequestDto { Username = userName, Password = Password1 }))).AccessToken;

        // Email không tồn tại: cùng kết quả, không gửi gì (không dò được tài khoản)
        await app.RunAsync(sp => Account(sp).RequestPasswordResetAsync("khong-co@ai.vn"));
        Assert.Empty(app.Emails.Sent);

        await app.RunAsync(sp => Account(sp).RequestPasswordResetAsync(CustomerEmail));
        var first = app.Emails.LastToken(CustomerEmail);
        await app.RunAsync(sp => Account(sp).RequestPasswordResetAsync(CustomerEmail));
        var second = app.Emails.LastToken(CustomerEmail);

        // DB không lưu token thô
        await using (var db = app.CreateDbContext())
            Assert.DoesNotContain(await db.Set<UserToken>().Select(x => x.TokenHash).ToListAsync(), x => x == first || x == second);

        // Link cũ hết tác dụng khi đã yêu cầu link mới
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).ResetPasswordAsync(new ResetPasswordDto { Token = first, NewPassword = Password2 })));

        await app.RunAsync(sp => Account(sp).ResetPasswordAsync(new ResetPasswordDto { Token = second, NewPassword = Password2 }));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).ResetPasswordAsync(new ResetPasswordDto { Token = second, NewPassword = "Again-Pass-3!" })));

        Assert.NotNull((await app.RunAsync(sp => Auth(sp).LoginAsync(new LoginRequestDto { Username = userName, Password = Password2 }))).AccessToken);
        Assert.False(await TokenStillValidAsync(app, oldJwt));
        await using (var db = app.CreateDbContext())
            Assert.NotNull((await db.Set<es.User>().AsNoTracking().SingleAsync(x => x.Id == CustomerId)).EmailConfirmedAt);   // nhận được email = sở hữu email

        // Hết hạn
        await app.RunAsync(sp => Account(sp).RequestPasswordResetAsync(CustomerEmail));
        var expired = app.Emails.LastToken(CustomerEmail);
        await using (var db = app.CreateDbContext())
        {
            var row = await db.Set<UserToken>().SingleAsync(x => x.TokenHash == AccountTokens.Hash(expired));
            row.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).ResetPasswordAsync(new ResetPasswordDto { Token = expired, NewPassword = "Late-Pass-4!" })));
    }

    [Fact]
    public async Task Registration_sends_a_verification_email_that_confirms_the_address_once()
    {
        await using var app = new AppHarness();
        var registered = await app.RunAsync(sp => Auth(sp).RegisterAsync(new RegisterRequestDto
            { Username = "khachmoi", Email = "khachmoi@shop.vn", Password = Password1 }));

        var token = app.Emails.LastToken("khachmoi@shop.vn");
        await app.RunAsync(sp => Account(sp).VerifyEmailAsync(token));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).VerifyEmailAsync(token)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).VerifyEmailAsync("token-bịa")));

        await using (var db = app.CreateDbContext())
            Assert.NotNull((await db.Set<es.User>().AsNoTracking().SingleAsync(x => x.Id == registered.Id)).EmailConfirmedAt);

        // Hồ sơ của tôi (GET api/User/me) thấy ngay: đã xác thực, ngày tạo, vai trò
        var me = await app.RunAsync(sp => sp.GetRequiredService<IUserService>().GetUserById(registered.Id));
        Assert.NotNull(me.EmailConfirmedAt);
        Assert.NotEqual(default, me.CreatedAt);
        Assert.Equal("Customer", me.RoleName);
        Assert.Equal(["Customer"], me.Roles);

        // Đã xác thực thì không gửi lại
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).SendEmailVerificationAsync(registered.Id)));

        // Token xác thực không dùng được để đặt lại mật khẩu (khác mục đích)
        await app.RunAsync(sp => Account(sp).SendEmailVerificationAsync(CustomerId));
        var verification = app.Emails.LastToken(CustomerEmail);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).ResetPasswordAsync(new ResetPasswordDto { Token = verification, NewPassword = Password2 })));
    }

    // A (s15): đổi email cần mật khẩu, chỉ có hiệu lực khi chủ email mới bấm link; email cũ được báo + có link hủy
    [Fact]
    public async Task Email_change_needs_the_password_and_the_new_mailbox_and_tells_the_old_one()
    {
        await using var app = new AppHarness();
        await SetPasswordAsync(app, Password1);
        var userName = await UserNameAsync(app);
        var jwt = (await app.RunAsync(sp => Auth(sp).LoginAsync(new LoginRequestDto { Username = userName, Password = Password1 }))).AccessToken;
        app.ActAs(CustomerId, "Customer");

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).RequestEmailChangeAsync(new RequestEmailChangeDto { CurrentPassword = "sai", NewEmail = "moi@shop.vn" })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).RequestEmailChangeAsync(new RequestEmailChangeDto { CurrentPassword = Password1, NewEmail = CustomerEmail })));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Account(sp).RequestEmailChangeAsync(new RequestEmailChangeDto { CurrentPassword = Password1, NewEmail = "admin@gmail.com" })));

        // Sửa thẳng qua hồ sơ không còn được (khách)
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IUserService>().UpdateUserById(CustomerId,
            new UpdateUserDto { UserName = userName, Email = "lach@shop.vn", RoleID = 3 })));

        await app.RunAsync(sp => Account(sp).RequestEmailChangeAsync(new RequestEmailChangeDto { CurrentPassword = Password1, NewEmail = "moi@shop.vn" }));
        await using (var db = app.CreateDbContext())
        {
            var user = await db.Set<es.User>().AsNoTracking().SingleAsync(x => x.Id == CustomerId);
            Assert.Equal(CustomerEmail, user.Email);   // chưa đổi trước khi xác nhận
            Assert.Equal("moi@shop.vn", user.PendingEmail);
        }
        Assert.Contains(app.Emails.Sent, x => x.To == CustomerEmail && x.Body.Contains("moi@shop.vn"));
        var cancelToken = app.Emails.LastToken(CustomerEmail);

        await app.RunAsync(sp => Account(sp).ConfirmEmailChangeAsync(app.Emails.LastToken("moi@shop.vn")));
        await using (var db = app.CreateDbContext())
        {
            var user = await db.Set<es.User>().AsNoTracking().SingleAsync(x => x.Id == CustomerId);
            Assert.Equal("moi@shop.vn", user.Email);
            Assert.Null(user.PendingEmail);
            Assert.NotNull(user.EmailConfirmedAt);
        }
        Assert.Equal("Email tài khoản đã được đổi", app.Emails.Sent.Last(x => x.To == CustomerEmail).Subject);
        Assert.False(await TokenStillValidAsync(app, jwt));   // các phiên cũ bị đăng xuất
        // Link hủy cũ hết tác dụng sau khi đã xác nhận
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).CancelEmailChangeAsync(cancelToken)));
    }

    [Fact]
    public async Task The_old_mailbox_can_cancel_an_email_change_it_did_not_ask_for()
    {
        await using var app = new AppHarness();
        await SetPasswordAsync(app, Password1);
        var userName = await UserNameAsync(app);
        var jwt = (await app.RunAsync(sp => Auth(sp).LoginAsync(new LoginRequestDto { Username = userName, Password = Password1 }))).AccessToken;
        app.ActAs(CustomerId, "Customer");

        await app.RunAsync(sp => Account(sp).RequestEmailChangeAsync(new RequestEmailChangeDto { CurrentPassword = Password1, NewEmail = "keXau@shop.vn" }));
        var confirmToken = app.Emails.LastToken("keXau@shop.vn");

        await app.RunAsync(sp => Account(sp).CancelEmailChangeAsync(app.Emails.LastToken(CustomerEmail)));

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Account(sp).ConfirmEmailChangeAsync(confirmToken)));
        await using (var db = app.CreateDbContext())
        {
            var user = await db.Set<es.User>().AsNoTracking().SingleAsync(x => x.Id == CustomerId);
            Assert.Equal(CustomerEmail, user.Email);
            Assert.Null(user.PendingEmail);
        }
        Assert.False(await TokenStillValidAsync(app, jwt));   // phiên có thể đã bị chiếm → đăng xuất
    }

    // B (s15): mỗi lần mật khẩu đổi, chủ tài khoản nhận email báo
    [Fact]
    public async Task Password_changes_and_resets_send_a_security_notice()
    {
        await using var app = new AppHarness();
        await SetPasswordAsync(app, Password1);
        app.ActAs(CustomerId, "Customer");

        await app.RunAsync(sp => Account(sp).ChangePasswordAsync(new ChangePasswordDto { CurrentPassword = Password1, NewPassword = Password2 }));
        Assert.Equal("Mật khẩu tài khoản vừa được đổi", app.Emails.Sent.Last(x => x.To == CustomerEmail).Subject);

        await app.RunAsync(sp => Account(sp).RequestPasswordResetAsync(CustomerEmail));
        await app.RunAsync(sp => Account(sp).ResetPasswordAsync(new ResetPasswordDto { Token = app.Emails.LastToken(CustomerEmail), NewPassword = "Third-Pass-3!" }));
        Assert.Equal(2, app.Emails.Sent.Count(x => x.To == CustomerEmail && x.Subject == "Mật khẩu tài khoản vừa được đổi"));
    }
}
