using System.Text.RegularExpressions;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

// Khởi động an toàn cho môi trường thật (s15c, 2026-10-21):
// 1. EnsureNoDemoDataAsync — ngoài Development, DB còn dữ liệu demo của HasData (user admin/customer02/minh khóa "!",
//    giao dịch "VNPAY-SEED-0001") → DỪNG khởi động (fail closed). Migration RemoveDemoSeedData tự xóa demo trên DB mới
//    tinh; DB đã lẫn dữ liệu thật phải được dọn có chủ đích (docs/deployment.md §3). Ghi đè có chủ đích:
//    DemoData:AllowOutsideDevelopment = true (vd. staging dùng bản sao DB dev).
// 2. EnsureAdminAsync — chưa có Admin hoạt động nào và có cấu hình Bootstrap:Admin:* (secret store) → tạo Admin đầu tiên
//    (email coi như đã xác thực: người vận hành tự cấu hình). Đã có Admin → bỏ qua cấu hình (không đổi mật khẩu ai).
public class BootstrapAdminOptions
{
    public const string SectionName = "Bootstrap:Admin";

    public string? UserName { get; set; }
    public string? Email { get; set; }
    public string? Password { get; set; }
}

public static class ProductionBootstrap
{
    public const string AllowDemoDataKey = "DemoData:AllowOutsideDevelopment";

    // Dấu hiệu dữ liệu demo của DataSeeder (HasData) — đổi DataSeeder thì đổi theo (test CommittedDevSeedTests giữ khớp)
    public static readonly IReadOnlyList<string> DemoUserNames = ["admin", "customer02", "minh"];
    public const string DemoPaymentReference = "VNPAY-SEED-0001";

    public static async Task<bool> HasDemoDataAsync(StoreDbContext db, CancellationToken cancellationToken = default) =>
        await db.Set<Payment>().AnyAsync(x => x.ProviderTransactionId == DemoPaymentReference, cancellationToken) ||
        await db.Set<User>().AnyAsync(x => x.Id <= 3 && DemoUserNames.Contains(x.UserName) &&
            x.HashedPassword == PasswordHashing.DisabledPasswordMarker, cancellationToken);

    public static async Task EnsureNoDemoDataAsync(StoreDbContext db, IConfiguration configuration, bool isDevelopment, CancellationToken cancellationToken = default)
    {
        if (isDevelopment || configuration.GetValue<bool>(AllowDemoDataKey))
            return;

        if (await HasDemoDataAsync(db, cancellationToken))
            throw new InvalidOperationException(
                "DB còn dữ liệu demo (user/đơn/sản phẩm mẫu) ngoài môi trường Development. Dùng DB mới (migration RemoveDemoSeedData tự xóa demo) " +
                $"hoặc dọn theo docs/deployment.md §3; ghi đè có chủ đích bằng {AllowDemoDataKey}=true.");
    }

    // Trả về true khi vừa tạo Admin
    public static async Task<bool> EnsureAdminAsync(StoreDbContext db, BootstrapAdminOptions? options, ILogger logger, bool isDevelopment, CancellationToken cancellationToken = default)
    {
        var hasActiveAdmin = await db.Set<User>().AnyAsync(x => x.DeletedAt == null && x.LockedAt == null &&
            x.HashedPassword != PasswordHashing.DisabledPasswordMarker &&
            (x.Role.RoleName == "Admin" ||
             db.Set<UserRole>().Any(ur => ur.UserId == x.Id && db.Set<Role>().Any(r => r.Id == ur.RoleId && r.RoleName == "Admin"))),
            cancellationToken);
        if (hasActiveAdmin)
            return false;

        if (string.IsNullOrWhiteSpace(options?.UserName) || string.IsNullOrWhiteSpace(options.Email) || string.IsNullOrWhiteSpace(options.Password))
        {
            if (!isDevelopment)
                logger.LogCritical("Chưa có tài khoản Admin hoạt động nào. Cấu hình {Section}:UserName/Email/Password (secret store) rồi khởi động lại.", BootstrapAdminOptions.SectionName);
            return false;
        }

        var userName = options.UserName.Trim();
        var email = options.Email.Trim();
        if (options.Password.Length < 7 || !Regex.IsMatch(options.Password, PasswordRules.Pattern))
            throw new InvalidOperationException($"{BootstrapAdminOptions.SectionName}:Password không đạt quy tắc mật khẩu: {PasswordRules.Message}");
        if (!email.Contains('@'))
            throw new InvalidOperationException($"{BootstrapAdminOptions.SectionName}:Email không hợp lệ.");
        if (await db.Set<User>().AnyAsync(x => x.UserName == userName || x.Email == email, cancellationToken))
            throw new InvalidOperationException($"{BootstrapAdminOptions.SectionName}: tên đăng nhập hoặc email đã tồn tại.");

        var adminRole = await db.Set<Role>().SingleAsync(x => x.RoleName == "Admin", cancellationToken);
        var now = DateTime.UtcNow;
        var admin = new User
        {
            UserName = userName,
            Email = email,
            HashedPassword = PasswordHashing.Hash(options.Password),
            RoleID = adminRole.Id,
            EmailConfirmedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Add(admin);
        await db.SaveChangesAsync(cancellationToken);
        db.Add(new UserRole { UserId = admin.Id, RoleId = adminRole.Id, CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);

        logger.LogWarning("Đã tạo Admin đầu tiên '{UserName}' từ {Section}. Xóa mật khẩu khỏi cấu hình sau khi đăng nhập và đổi mật khẩu.",
            userName, BootstrapAdminOptions.SectionName);
        return true;
    }
}
