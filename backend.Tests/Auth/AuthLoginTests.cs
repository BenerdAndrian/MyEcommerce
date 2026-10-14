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
            new UnitOfWork(context));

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
            .LoginAsync(new LoginRequestDto { Username = "seller01", Password = DevPassword });
        Assert.False(string.IsNullOrEmpty(result.AccessToken));
    }
}
