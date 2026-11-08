using backend.Tests.Fakes;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace backend.Tests.Auth;

// Gia hạn phiên: refresh token dùng một lần, đổi lấy cặp mới; dùng lại sau ân hạn → thu hồi cả họ;
// đổi mật khẩu / đăng xuất / không dùng quá lâu → phải đăng nhập lại
public class SessionRefreshTests
{
    private const string Password = "Dev-Only-Pass1!";
    private static readonly DateTime Start = new(2026, 11, 8, 8, 0, 0, DateTimeKind.Utc);
    private static readonly SessionOptions Session = new() { RefreshIdleDays = 14, RefreshAbsoluteDays = 30, ReuseGraceSeconds = 30 };

    private static AuthService CreateService(ef.StoreDbContext context, TimeProvider time) =>
        new(new RoleRepository(context), new AuthRepository(context), new UserRepository(context),
            Options.Create(new JwtSettings { Key = "test-signing-key-at-least-32-bytes-long!!", Issuer = "test", Audience = "test" }),
            new UnitOfWork(context),
            new UserRoleService(new BaseRepository<UserRole>(context), new BaseRepository<es.Role>(context), new UserRepository(context),
                new TestCurrentUser { UserId = 1, Role = "Admin" }, new UnitOfWork(context)),
            new AccountService(context, new TestCurrentUser { UserId = 1, Role = "Admin" }, new RecordingEmailSender(), Options.Create(new EmailOptions()),
                new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()),
                time, Microsoft.Extensions.Logging.Abstractions.NullLogger<AccountService>.Instance),
            new NoDeletionRequests(), time,
            new RefreshTokenService(context, Options.Create(Session), time));

    private sealed class NoDeletionRequests : IAccountDeletionService
    {
        public Task<AccountDeletionStatusDto> RequestAsync(AccountDeletionRequestDto request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<List<AccountDeletionReasonDto>> GetReasonsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> CancelOnLoginAsync(es.User user, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<int> ProcessDueAsync(DateTime? now = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> SendRemindersAsync(DateTime? now = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static async Task<es.User> AdminWithPasswordAsync(ef.StoreDbContext context)
    {
        var admin = await context.Users.SingleAsync(x => x.UserName == "admin");
        admin.HashedPassword = PasswordHashing.Hash(Password);
        admin.EmailConfirmedAt = Start;
        await context.SaveChangesAsync();
        return admin;
    }

    private static Task<LoginResponseDto> LoginAsync(AuthService auth) =>
        auth.LoginAsync(new LoginRequestDto { Username = "admin", Password = Password });

    [Fact]
    public async Task Refresh_rotates_the_token_and_a_late_reuse_revokes_the_whole_session()
    {
        using var db = new SqliteTestDb();
        using var context = db.CreateContext();
        await AdminWithPasswordAsync(context);
        var time = new FixedTimeProvider(Start);
        var auth = CreateService(context, time);

        var login = await LoginAsync(auth);
        Assert.False(string.IsNullOrEmpty(login.RefreshToken));
        Assert.Equal(Start.AddDays(14), login.RefreshExpiresAt);

        time.UtcNow = Start.AddMinutes(61);   // access token đã hết hạn
        var first = await auth.RefreshAsync(login.RefreshToken);
        Assert.NotEqual(login.RefreshToken, first.RefreshToken);
        Assert.False(string.IsNullOrEmpty(first.AccessToken));

        // Hai request song song cùng gửi token cũ: trong ân hạn vẫn được (không coi là đánh cắp)
        time.UtcNow = Start.AddMinutes(61).AddSeconds(10);
        var parallel = await auth.RefreshAsync(login.RefreshToken);
        Assert.NotEqual(first.RefreshToken, parallel.RefreshToken);

        // Quá ân hạn mà token cũ còn bị dùng → có bản sao bị lộ: 401 và mọi token của phiên bị thu hồi
        time.UtcNow = Start.AddMinutes(63);
        await Assert.ThrowsAsync<UnauthorizedException>(() => auth.RefreshAsync(login.RefreshToken));
        await Assert.ThrowsAsync<UnauthorizedException>(() => auth.RefreshAsync(first.RefreshToken));
        await Assert.ThrowsAsync<UnauthorizedException>(() => auth.RefreshAsync(parallel.RefreshToken));
        Assert.All(await context.Set<RefreshToken>().AsNoTracking().ToListAsync(), x => Assert.NotNull(x.RevokedAt));
    }

    [Fact]
    public async Task Password_change_logout_and_idle_time_end_the_session()
    {
        using var db = new SqliteTestDb();
        using var context = db.CreateContext();
        var admin = await AdminWithPasswordAsync(context);
        var time = new FixedTimeProvider(Start);
        var auth = CreateService(context, time);

        // Đổi mật khẩu (stamp đổi) → refresh cấp trước đó không dùng được
        var beforeChange = await LoginAsync(auth);
        admin.SecurityStamp = Guid.NewGuid().ToString("N");
        await context.SaveChangesAsync();
        await Assert.ThrowsAsync<UnauthorizedException>(() => auth.RefreshAsync(beforeChange.RefreshToken));

        // Đăng xuất → thu hồi
        var session = await LoginAsync(auth);
        await auth.LogoutAsync(session.RefreshToken);
        await Assert.ThrowsAsync<UnauthorizedException>(() => auth.RefreshAsync(session.RefreshToken));

        // Dùng đều thì gia hạn tới hạn cứng 30 ngày; bỏ không quá 14 ngày → hết
        var active = await LoginAsync(auth);
        time.UtcNow = Start.AddDays(13);
        var renewed = await auth.RefreshAsync(active.RefreshToken);
        Assert.Equal(Start.AddDays(27), renewed.RefreshExpiresAt);
        time.UtcNow = Start.AddDays(26);
        var capped = await auth.RefreshAsync(renewed.RefreshToken);
        Assert.Equal(Start.AddDays(30), capped.RefreshExpiresAt);   // không vượt hạn cứng
        time.UtcNow = Start.AddDays(30);
        await Assert.ThrowsAsync<UnauthorizedException>(() => auth.RefreshAsync(capped.RefreshToken));

        await Assert.ThrowsAsync<UnauthorizedException>(() => auth.RefreshAsync("không-phải-token"));
        await Assert.ThrowsAsync<UnauthorizedException>(() => auth.RefreshAsync(null));
    }

    [Fact]
    public void Rules_judge_tokens_by_revocation_expiry_and_replacement_age()
    {
        RefreshToken Token(DateTime? replaced = null, DateTime? revoked = null) => new()
        {
            ExpiresAt = Start.AddDays(14), AbsoluteExpiresAt = Start.AddDays(30), ReplacedAt = replaced, RevokedAt = revoked
        };
        Assert.Equal(RefreshVerdict.Valid, RefreshTokenRules.Judge(Token(), Start, 30));
        Assert.Equal(RefreshVerdict.GraceReplay, RefreshTokenRules.Judge(Token(replaced: Start), Start.AddSeconds(30), 30));
        Assert.Equal(RefreshVerdict.Reused, RefreshTokenRules.Judge(Token(replaced: Start), Start.AddSeconds(31), 30));
        Assert.Equal(RefreshVerdict.Revoked, RefreshTokenRules.Judge(Token(revoked: Start), Start, 30));
        Assert.Equal(RefreshVerdict.Expired, RefreshTokenRules.Judge(Token(), Start.AddDays(14), 30));
        Assert.Equal(Start.AddDays(30), RefreshTokenRules.NextExpiry(Start.AddDays(20), 14, Start.AddDays(30)));
    }
}
