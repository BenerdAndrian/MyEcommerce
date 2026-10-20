using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests.Infrastructure;

// s15c: ngoài Development không chạy trên DB còn dữ liệu demo; Admin đầu tiên tạo từ Bootstrap:Admin khi chưa có Admin
// hoạt động. Seed harness = HasData (có demo, Admin id 1 bị khóa mật khẩu "!" = không hoạt động).
public class ProductionBootstrapTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(x => x.Key, x => (string?)x.Value)).Build();

    [Fact]
    public async Task Demo_data_stops_startup_outside_development_unless_explicitly_allowed()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        Assert.True(await ProductionBootstrap.HasDemoDataAsync(context));

        await ProductionBootstrap.EnsureNoDemoDataAsync(context, Config(), isDevelopment: true);
        await ProductionBootstrap.EnsureNoDemoDataAsync(context, Config((ProductionBootstrap.AllowDemoDataKey, "true")), isDevelopment: false);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProductionBootstrap.EnsureNoDemoDataAsync(context, Config(), isDevelopment: false));
        Assert.Contains("dữ liệu demo", error.Message);

        // Markers khớp DataSeeder: đổi seed thì guard phải đổi theo
        Assert.All(ProductionBootstrap.DemoUserNames, name => Assert.True(context.Users.Any(x => x.UserName == name)));
        Assert.True(context.Set<es.Payment>().Any(x => x.ProviderTransactionId == ProductionBootstrap.DemoPaymentReference));
    }

    [Fact]
    public async Task First_admin_is_created_once_from_configuration_with_a_valid_password()
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();
        var options = new BootstrapAdminOptions { UserName = "shop_owner", Email = "owner@shop.example", Password = "Owner-Pass-123!" };

        // Thiếu cấu hình: không tạo (production log Critical)
        Assert.False(await ProductionBootstrap.EnsureAdminAsync(context, null, NullLogger.Instance, isDevelopment: false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ProductionBootstrap.EnsureAdminAsync(context,
            new BootstrapAdminOptions { UserName = "x", Email = "x@y.z", Password = "weak" }, NullLogger.Instance, false));

        Assert.True(await ProductionBootstrap.EnsureAdminAsync(context, options, NullLogger.Instance, isDevelopment: false));
        var admin = await context.Users.Include(x => x.Role).AsNoTracking().SingleAsync(x => x.UserName == "shop_owner");
        Assert.Equal("Admin", admin.Role.RoleName);
        Assert.NotNull(admin.EmailConfirmedAt);
        Assert.True(PasswordHashing.Verify("Owner-Pass-123!", admin.HashedPassword));
        Assert.True(await context.Set<UserRole>().AnyAsync(x => x.UserId == admin.Id));

        // Đã có Admin hoạt động: cấu hình bị bỏ qua (không tạo thêm, không đổi mật khẩu)
        Assert.False(await ProductionBootstrap.EnsureAdminAsync(context,
            new BootstrapAdminOptions { UserName = "other", Email = "o@shop.example", Password = "Other-Pass-123!" }, NullLogger.Instance, false));
        Assert.False(await context.Users.AnyAsync(x => x.UserName == "other"));
    }
}
