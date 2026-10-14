using ef;
using Microsoft.EntityFrameworkCore;

// Chỉ gọi ở Development (Program.cs). User demo trong HasData có HashedPassword = "!" (khoá đăng nhập);
// nếu user-secrets có "DevSeed:DemoUserPassword" thì đặt bcrypt hash của nó cho các user còn bị khoá.
// Không ghi đè user đã có mật khẩu thật. Không có config → không làm gì.
public static class DemoUserPasswordSeeder
{
    public const string ConfigKey = "DevSeed:DemoUserPassword";

    public static async Task<int> SeedAsync(StoreDbContext context, string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
            return 0;

        var lockedUsers = await context.Users
            .Where(x => x.HashedPassword == PasswordHashing.DisabledPasswordMarker)
            .ToListAsync();

        foreach (var user in lockedUsers)
            user.HashedPassword = PasswordHashing.Hash(password);

        if (lockedUsers.Count > 0)
            await context.SaveChangesAsync();

        return lockedUsers.Count;
    }
}
