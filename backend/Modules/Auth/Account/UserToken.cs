using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Token dùng một lần gửi qua email (đặt lại mật khẩu, xác thực email). DB chỉ lưu SHA-256 của token:
// lộ bảng này cũng không dùng được token. Hết hạn sau ExpiresAt; dùng xong ghi UsedAt (không dùng lại).
public class UserToken : Entity
{
    public int UserId { get; set; }
    public UserTokenPurpose Purpose { get; set; }
    public string TokenHash { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
}

public enum UserTokenPurpose
{
    PasswordReset = 1,
    EmailVerification = 2,
    // Gửi tới email MỚI: bấm để xác nhận đổi email
    EmailChange = 3,
    // Gửi tới email CŨ: bấm để hủy yêu cầu đổi email (không phải mình yêu cầu)
    EmailChangeCancel = 4
}

public class UserTokenConfiguration : IEntityTypeConfiguration<UserToken>
{
    public void Configure(EntityTypeBuilder<UserToken> builder)
    {
        builder.ToTable("UserTokens");
        builder.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        // Tra cứu theo hash khi khách bấm link; hash trùng (gần như không thể) bị DB chặn
        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.HasIndex(x => new { x.UserId, x.Purpose });
        builder.HasOne<es.User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public static class AccountTokens
{
    // 32 byte ngẫu nhiên an toàn (CSPRNG), dạng base64url để đặt vào link
    public static (string Raw, string Hash) Generate()
    {
        var raw = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        return (raw, Hash(raw));
    }

    public static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
