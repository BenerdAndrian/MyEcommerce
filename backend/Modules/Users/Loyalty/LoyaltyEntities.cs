using System.ComponentModel.DataAnnotations;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public enum LoyaltyEntryKind
{
    // Đơn hoàn tất: cộng điểm theo tiền hàng đã trả
    Earn = 0,
    // Hoàn tiền sau khi đã cộng điểm: trừ phần điểm của hàng được hoàn
    RefundDeduct = 1,
    // s15q: Admin cộng / trừ tay (có lý do; CountsForRank tùy chọn)
    Adjustment = 2,
    // s15q: dùng điểm giảm giá đơn hàng (không ảnh hưởng hạng)
    Redeem = 3,
    // s15q: trả lại điểm đã dùng khi đơn bị hủy / hết hạn thanh toán (không ảnh hưởng hạng)
    RedeemReturn = 4,
    // s15q: phần điểm còn lại của một lô đã hết hạn (ghi để khách thấy; không ảnh hưởng hạng)
    Expire = 5,
    // s15v (design/pos-line-cancel.md LC1): trả lại phần điểm đã dùng của phần hàng hủy riêng tại quầy (nhiều dòng / đơn, khóa SourceKey)
    RedeemPartReturn = 6
}

// Sổ điểm hạng thành viên: mỗi thay đổi điểm 1 dòng (không sửa / xóa). Điểm của khách = tổng các dòng trong cửa sổ.
public class LoyaltyPointEntry : Entity
{
    public int UserId { get; set; }
    public LoyaltyEntryKind Kind { get; set; }
    // null với dòng không gắn đơn (Admin điều chỉnh, điểm hết hạn)
    public int? OrderId { get; set; }
    public int? PaymentRefundId { get; set; }

    // Dương khi cộng, âm khi trừ
    public int Points { get; set; }

    // Tiền hàng làm căn cứ (đã trả ròng khi cộng, phần hoàn khi trừ)
    public decimal BasisAmount { get; set; }

    // Snapshot tỷ lệ lúc cộng: trừ điểm khi hoàn tiền dùng đúng tỷ lệ này dù admin đã đổi
    public int MoneyPerPoint { get; set; }

    // Lúc phát sinh (đơn hoàn tất / hoàn tiền xong) — dùng cho cửa sổ ExpirationDays
    public DateTime OccurredAt { get; set; }
    public DateTime CreatedAt { get; set; }

    [StringLength(500)]
    public string? Note { get; set; }

    // s15q: dòng có tính vào điểm hạng không (dùng điểm / trả điểm / hết hạn: không; Admin điều chỉnh: tùy chọn)
    public bool CountsForRank { get; set; } = true;

    // s15q — lô điểm tiêu được (chỉ dòng dương): phần còn lại (null = chưa bị dùng, còn nguyên Points) và hạn dùng
    // (snapshot Loyalty.PointLifetimeMonths lúc cộng; null = không hết hạn). Xem LoyaltyWalletRules.
    public int? SpendableRemaining { get; set; }
    public DateTime? ExpiresAt { get; set; }

    // s15q: Admin đã điều chỉnh (null = hệ thống)
    public int? CreatedByUserId { get; set; }

    // s15q: đã nhắc khách lô điểm sắp hết hạn
    public DateTime? ExpiryReminderSentAt { get; set; }

    // s15v: khóa idempotency của dòng sinh nhiều lần cho một đơn (RedeemPartReturn: một lần hủy dòng tại quầy)
    [StringLength(100)]
    public string? SourceKey { get; set; }
}

// s15q: một dòng mỗi khách, chỉ để khóa lạc quan (Version) mọi thao tác làm giảm điểm tiêu được: hai lần dùng điểm /
// trừ điểm cùng lúc không thể tiêu trùng một lô (bên sau lỗi concurrency → 409, thử lại).
public class LoyaltyAccount : Entity
{
    public int UserId { get; set; }
    public int Version { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class LoyaltyAccountConfiguration : IEntityTypeConfiguration<LoyaltyAccount>
{
    public void Configure(EntityTypeBuilder<LoyaltyAccount> builder)
    {
        builder.ToTable("LoyaltyAccounts");
        builder.HasIndex(x => x.UserId).IsUnique();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class LoyaltyPointEntryConfiguration : IEntityTypeConfiguration<LoyaltyPointEntry>
{
    public void Configure(EntityTypeBuilder<LoyaltyPointEntry> builder)
    {
        builder.ToTable("LoyaltyPointEntries");
        builder.Property(x => x.BasisAmount).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.UserId, x.OccurredAt });
        // ⚙️ Idempotency (handler chạy at-least-once): mỗi đơn cộng 1 lần, mỗi lần hoàn tiền trừ tối đa 1 lần
        // (s15q: dòng không gắn đơn — điều chỉnh, hết hạn — không thuộc ràng buộc này)
        builder.HasIndex(x => new { x.OrderId, x.Kind }).IsUnique().HasFilter("[PaymentRefundId] IS NULL AND [OrderId] IS NOT NULL AND [SourceKey] IS NULL");
        builder.HasIndex(x => x.SourceKey).IsUnique().HasFilter("[SourceKey] IS NOT NULL");
        builder.Property(x => x.CountsForRank).HasDefaultValue(true);
        builder.HasIndex(x => x.PaymentRefundId).IsUnique().HasFilter("[PaymentRefundId] IS NOT NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

public class UserRankLoyaltyConfiguration : IEntityTypeConfiguration<UserRank>
{
    public void Configure(EntityTypeBuilder<UserRank> builder)
    {
        // ⚙️ Mỗi user tối đa 1 hạng hiện tại: 2 sự kiện cùng lúc không tạo 2 dòng (bên sau lỗi → dispatcher thử lại)
        builder.HasIndex(x => x.UserId).IsUnique().HasFilter("[ExpiredAt] IS NULL").HasDatabaseName("IX_UserRanks_UserId_Current");
        // Index thường cho FK + lịch sử hạng (index lọc ở trên chỉ phủ dòng hiện tại)
        builder.HasIndex(x => new { x.UserId, x.ExpiredAt }).HasDatabaseName("IX_UserRanks_UserId_ExpiredAt");
    }
}
