using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Options;

// Gia hạn phiên: access token (JWT) sống ngắn; refresh token dài hạn đổi lấy cặp mới mà không cần đăng nhập lại.
// DB chỉ lưu SHA-256 của refresh token (như UserToken). Mỗi lần dùng → cấp token mới cùng "họ" (FamilyId), token cũ ghi ReplacedAt.
// Token đã thay mà còn bị dùng lại sau khoảng ân hạn = có người cầm bản sao → thu hồi cả họ (mọi thiết bị của phiên đó phải đăng nhập lại).
public class RefreshToken : Entity
{
    public int UserId { get; set; }
    public Guid FamilyId { get; set; }
    public string TokenHash { get; set; } = null!;
    // SecurityStamp lúc cấp: đổi mật khẩu / đăng xuất mọi nơi đổi stamp → token cấp trước đó hết dùng được
    public string SecurityStamp { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    // Hạn của chính token này (không dùng quá lâu thì hết) — không vượt AbsoluteExpiresAt
    public DateTime ExpiresAt { get; set; }
    // Hạn cứng của cả họ: tới đây phải đăng nhập lại dù vẫn dùng đều
    public DateTime AbsoluteExpiresAt { get; set; }
    public DateTime? ReplacedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.SecurityStamp).HasMaxLength(100);
        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.HasIndex(x => x.FamilyId);
        builder.HasIndex(x => new { x.UserId, x.ExpiresAt });
        builder.HasOne<es.User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
    }
}

// Cấu hình hạ tầng (appsettings "Auth:Session"), không phải giá trị nghiệp vụ
public sealed class SessionOptions
{
    public const string SectionName = "Auth:Session";
    // Không mở trang trong ngần này ngày → phải đăng nhập lại
    public int RefreshIdleDays { get; set; } = 14;
    // Dù dùng liên tục, sau ngần này ngày kể từ lần đăng nhập vẫn phải đăng nhập lại
    public int RefreshAbsoluteDays { get; set; } = 30;
    // Nhiều request song song cùng đổi một token (trình duyệt mở nhiều tab / BFF nhiều worker): trong khoảng này không coi là đánh cắp
    public int ReuseGraceSeconds { get; set; } = 30;
}

public enum RefreshVerdict
{
    Valid,
    // Đã thay nhưng còn trong khoảng ân hạn: cấp thêm token cùng họ, không thu hồi
    GraceReplay,
    // Đã thay từ lâu mà còn dùng lại: thu hồi cả họ
    Reused,
    Expired,
    Revoked
}

// Luật thuần (không I/O) để test được
public static class RefreshTokenRules
{
    public static RefreshVerdict Judge(RefreshToken token, DateTime now, int graceSeconds)
    {
        if (token.RevokedAt != null) return RefreshVerdict.Revoked;
        if (token.ExpiresAt <= now || token.AbsoluteExpiresAt <= now) return RefreshVerdict.Expired;
        if (token.ReplacedAt is { } replaced)
            return now - replaced <= TimeSpan.FromSeconds(Math.Max(0, graceSeconds)) ? RefreshVerdict.GraceReplay : RefreshVerdict.Reused;
        return RefreshVerdict.Valid;
    }

    // Hạn của token mới: idle tính từ bây giờ, không vượt hạn cứng của họ
    public static DateTime NextExpiry(DateTime now, int idleDays, DateTime absoluteExpiresAt)
    {
        var idle = now.AddDays(Math.Max(1, idleDays));
        return idle < absoluteExpiresAt ? idle : absoluteExpiresAt;
    }
}

public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAt);
public sealed record RotatedRefreshToken(int UserId, string SecurityStamp, IssuedRefreshToken Next);

public interface IRefreshTokenService
{
    Task<IssuedRefreshToken> IssueAsync(int userId, string? securityStamp, CancellationToken ct = default);
    // null = token không dùng được (hết hạn, thu hồi, dùng lại → đã thu hồi cả họ)
    Task<RotatedRefreshToken?> RotateAsync(string? raw, CancellationToken ct = default);
    Task RevokeFamilyAsync(string? raw, CancellationToken ct = default);
}

public sealed class RefreshTokenService(StoreDbContext db, IOptions<SessionOptions> options, TimeProvider time) : IRefreshTokenService
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;
    private SessionOptions Options => options.Value;

    public async Task<IssuedRefreshToken> IssueAsync(int userId, string? securityStamp, CancellationToken ct = default)
    {
        var now = Now;
        var absolute = now.AddDays(Math.Max(1, Options.RefreshAbsoluteDays));
        return await AddAsync(userId, securityStamp, Guid.NewGuid(), absolute, now, ct);
    }

    public async Task<RotatedRefreshToken?> RotateAsync(string? raw, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var hash = AccountTokens.Hash(raw);
        var token = await db.Set<RefreshToken>().AsNoTracking().SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (token == null) return null;

        var now = Now;
        switch (RefreshTokenRules.Judge(token, now, Options.ReuseGraceSeconds))
        {
            case RefreshVerdict.Revoked:
            case RefreshVerdict.Expired:
                return null;
            case RefreshVerdict.Reused:
                await RevokeFamilyAsync(token.FamilyId, now, ct);
                return null;
            case RefreshVerdict.Valid:
                // ⚙️ Chỉ một request "thắng" lượt thay token: UPDATE có điều kiện; thua → coi như replay trong ân hạn
                await db.Set<RefreshToken>()
                    .Where(x => x.Id == token.Id && x.ReplacedAt == null && x.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReplacedAt, now), ct);
                break;
        }

        var next = await AddAsync(token.UserId, token.SecurityStamp, token.FamilyId, token.AbsoluteExpiresAt, now, ct);
        return new RotatedRefreshToken(token.UserId, token.SecurityStamp, next);
    }

    public async Task RevokeFamilyAsync(string? raw, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;
        var hash = AccountTokens.Hash(raw);
        var family = await db.Set<RefreshToken>().AsNoTracking().Where(x => x.TokenHash == hash).Select(x => (Guid?)x.FamilyId).SingleOrDefaultAsync(ct);
        if (family is { } id)
            await RevokeFamilyAsync(id, Now, ct);
    }

    private Task RevokeFamilyAsync(Guid familyId, DateTime now, CancellationToken ct) =>
        db.Set<RefreshToken>()
            .Where(x => x.FamilyId == familyId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);

    private async Task<IssuedRefreshToken> AddAsync(int userId, string? stamp, Guid familyId, DateTime absolute, DateTime now, CancellationToken ct)
    {
        var (raw, hash) = AccountTokens.Generate();
        var expires = RefreshTokenRules.NextExpiry(now, Options.RefreshIdleDays, absolute);
        db.Set<RefreshToken>().Add(new RefreshToken
        {
            UserId = userId, FamilyId = familyId, TokenHash = hash, SecurityStamp = stamp ?? "",
            CreatedAt = now, ExpiresAt = expires, AbsoluteExpiresAt = absolute
        });
        await db.SaveChangesAsync(ct);
        return new IssuedRefreshToken(raw, expires);
    }
}
