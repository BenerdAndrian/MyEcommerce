using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace backend.Tests.Auth;

public class AuthLoginTests
{
    private const string DevPassword = "Dev-Only-Pass1!";

    private static AuthService CreateService(ef.StoreDbContext context) =>
        new(new RoleRepository(context), new AuthRepository(context), new UserRepository(context),
            Options.Create(new JwtSettings
            {
                Key = "test-signing-key-at-least-32-bytes-long!!",
                Issuer = "test",
                Audience = "test"
            }),
            new UnitOfWork(context),
            new UserRoleService(
                new BaseRepository<UserRole>(context),
                new BaseRepository<es.Role>(context),
                new UserRepository(context),
                new backend.Tests.Fakes.TestCurrentUser { UserId = 1, Role = "Admin" },
                new UnitOfWork(context)),
            new AccountService(context, new backend.Tests.Fakes.TestCurrentUser { UserId = 1, Role = "Admin" },
                new RecordingEmailSender(), Options.Create(new EmailOptions()),
                new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()),
                TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<AccountService>.Instance),
            new NoDeletionRequests(), TimeProvider.System,
            new RefreshTokenService(context, Options.Create(new SessionOptions()), TimeProvider.System));

    // Đăng nhập ở đây không thử luồng yêu cầu xóa tài khoản (AccountDeletionTests)
    private sealed class NoDeletionRequests : IAccountDeletionService
    {
        public Task<AccountDeletionStatusDto> RequestAsync(AccountDeletionRequestDto request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<List<AccountDeletionReasonDto>> GetReasonsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> CancelOnLoginAsync(es.User user, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<int> ProcessDueAsync(DateTime? now = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> SendRemindersAsync(DateTime? now = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    [Theory]
    [InlineData("123456")]
    [InlineData(PasswordHashing.DisabledPasswordMarker)]
    [InlineData("")]
    [InlineData(null)]
    public void Verify_returns_false_for_values_that_are_not_bcrypt_hashes(string? stored)
    {
        Assert.False(PasswordHashing.Verify("123456", stored));
    }

    [Fact]
    public void Verify_checks_real_hashes()
    {
        var hash = PasswordHashing.Hash(DevPassword);

        Assert.True(PasswordHashing.Verify(DevPassword, hash));
        Assert.False(PasswordHashing.Verify("wrong", hash));
    }

    [Fact]
    public async Task Seeded_demo_users_cannot_log_in_and_get_401_not_500()
    {
        using var db = new SqliteTestDb();
        using var context = db.CreateContext();

        Assert.All(await context.Users.ToListAsync(),
            x => Assert.Equal(PasswordHashing.DisabledPasswordMarker, x.HashedPassword));

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            CreateService(context).LoginAsync(new LoginRequestDto { Username = "admin", Password = "123456" }));
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            CreateService(context).LoginAsync(new LoginRequestDto { Username = "admin", Password = PasswordHashing.DisabledPasswordMarker }));
    }

    [Fact]
    public async Task Unknown_username_gets_the_same_401_as_a_wrong_password()
    {
        using var db = new SqliteTestDb();
        using var context = db.CreateContext();

        var unknown = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            CreateService(context).LoginAsync(new LoginRequestDto { Username = "nobody", Password = "x" }));
        var wrong = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            CreateService(context).LoginAsync(new LoginRequestDto { Username = "admin", Password = "x" }));

        Assert.Equal(wrong.Message, unknown.Message);
    }

    [Fact]
    public async Task Dev_seeder_unlocks_only_locked_demo_users_and_login_then_works()
    {
        using var db = new SqliteTestDb();
        using var context = db.CreateContext();

        var admin = await context.Users.SingleAsync(x => x.UserName == "admin");
        var ownHash = PasswordHashing.Hash("Admin-Changed1!");
        admin.HashedPassword = ownHash;
        await context.SaveChangesAsync();

        Assert.Equal(0, await DemoUserPasswordSeeder.SeedAsync(context, null));
        var unlocked = await DemoUserPasswordSeeder.SeedAsync(context, DevPassword);

        Assert.Equal(2, unlocked);
        Assert.Equal(ownHash, (await context.Users.SingleAsync(x => x.UserName == "admin")).HashedPassword);
        Assert.Equal(0, await DemoUserPasswordSeeder.SeedAsync(context, DevPassword));

        var result = await CreateService(context)
            .LoginAsync(new LoginRequestDto { Username = "customer02", Password = DevPassword });
        Assert.False(string.IsNullOrEmpty(result.AccessToken));
    }

    [Fact]
    public async Task Login_puts_every_role_of_a_multi_role_account_in_the_jwt()
    {
        using var db = new SqliteTestDb();
        using var context = db.CreateContext();

        var admin = await context.Users.SingleAsync(x => x.UserName == "admin");
        admin.HashedPassword = PasswordHashing.Hash(DevPassword);
        admin.EmailConfirmedAt = DateTime.UtcNow;   // quy tắc C: role vận hành cần email đã xác thực
        await context.SaveChangesAsync();

        // Admin (vai trò chính) + Warehouse (bổ sung)
        var roles = new UserRoleService(
            new BaseRepository<UserRole>(context),
            new BaseRepository<es.Role>(context),
            new UserRepository(context),
            new backend.Tests.Fakes.TestCurrentUser { UserId = 1, Role = "Admin" },
            new UnitOfWork(context));
        var dto = await roles.AddAsync(admin.Id, "Warehouse");
        Assert.Equal(["Admin", "Warehouse"], dto.Roles);
        Assert.Equal("Admin", dto.PrimaryRole);
        await roles.AddAsync(admin.Id, "Warehouse"); // idempotent
        Assert.Single(await context.Set<UserRole>().Where(x => x.UserId == admin.Id && x.RoleId == 4).ToListAsync());
        await Assert.ThrowsAsync<BadRequestException>(() => roles.RemoveAsync(admin.Id, "Admin")); // vai trò chính
        await Assert.ThrowsAsync<NotFoundException>(() => roles.AddAsync(admin.Id, "NoSuchRole"));

        var token = (await CreateService(context).LoginAsync(new LoginRequestDto { Username = "admin", Password = DevPassword })).AccessToken;

        // Đọc lại như JwtBearer (MapInboundClaims mặc định true): mỗi role thành 1 claim, IsInRole đúng cho cả hai
        var handler = new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler { MapInboundClaims = true };
        var validated = await handler.ValidateTokenAsync(token, new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidIssuer = "test",
            ValidAudience = "test",
            IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                System.Text.Encoding.UTF8.GetBytes("test-signing-key-at-least-32-bytes-long!!"))
        });
        Assert.True(validated.IsValid);
        var principal = new System.Security.Claims.ClaimsPrincipal(validated.ClaimsIdentity);
        Assert.True(principal.IsInRole("Admin"));
        Assert.True(principal.IsInRole("Warehouse"));
        Assert.False(principal.IsInRole("Customer"));

        // Gỡ vai trò bổ sung → lần đăng nhập sau không còn claim Warehouse
        await roles.RemoveAsync(admin.Id, "Warehouse");
        var token2 = (await CreateService(context).LoginAsync(new LoginRequestDto { Username = "admin", Password = DevPassword })).AccessToken;
        var validated2 = await handler.ValidateTokenAsync(token2, new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidIssuer = "test",
            ValidAudience = "test",
            IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                System.Text.Encoding.UTF8.GetBytes("test-signing-key-at-least-32-bytes-long!!"))
        });
        Assert.False(new System.Security.Claims.ClaimsPrincipal(validated2.ClaimsIdentity).IsInRole("Warehouse"));
    }

    [Fact]
    public async Task Registered_users_get_their_primary_role_row()
    {
        using var db = new SqliteTestDb();
        using var context = db.CreateContext();

        var registered = await CreateService(context).RegisterAsync(new RegisterRequestDto
        {
            Username = "newcustomer",
            Email = "newcustomer@shop.invalid",
            Password = DevPassword
        });

        var row = await context.Set<UserRole>().SingleAsync(x => x.UserId == registered.Id);
        Assert.Equal(3, row.RoleId);
    }
}
