using System.ComponentModel.DataAnnotations;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public enum LoyaltyEntryKind
{
    // Đơn hoàn tất: cộng điểm theo tiền hàng đã trả
    Earn = 0,
    // Hoàn tiền sau khi đã cộng điểm: trừ phần điểm của hàng được hoàn
    RefundDeduct = 1
}

// Sổ điểm hạng thành viên: mỗi thay đổi điểm 1 dòng (không sửa / xóa). Điểm của khách = tổng các dòng trong cửa sổ.
public class LoyaltyPointEntry : Entity
{
    public int UserId { get; set; }
    public LoyaltyEntryKind Kind { get; set; }
    public int OrderId { get; set; }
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

    [StringLength(200)]
    public string? Note { get; set; }
}

public class LoyaltyPointEntryConfiguration : IEntityTypeConfiguration<LoyaltyPointEntry>
{
    public void Configure(EntityTypeBuilder<LoyaltyPointEntry> builder)
    {
        builder.ToTable("LoyaltyPointEntries");
        builder.Property(x => x.BasisAmount).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.UserId, x.OccurredAt });
        // ⚙️ Idempotency (handler chạy at-least-once): mỗi đơn cộng 1 lần, mỗi lần hoàn tiền trừ tối đa 1 lần
        builder.HasIndex(x => new { x.OrderId, x.Kind }).IsUnique().HasFilter("[PaymentRefundId] IS NULL");
        builder.HasIndex(x => x.PaymentRefundId).IsUnique().HasFilter("[PaymentRefundId] IS NOT NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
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
