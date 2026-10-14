using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class PromotionUsageReservationConfiguration
    : IEntityTypeConfiguration<PromotionUsageReservation>
{
    public void Configure(EntityTypeBuilder<PromotionUsageReservation> builder)
    {
        // Không cascade từ Order: order không bị xóa (chỉ chuyển Cancelled), giữ lịch sử
        builder.HasOne(x => x.Order)
            .WithMany()
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Promotion>()
            .WithMany()
            .HasForeignKey(x => x.PromotionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PromotionVoucher>()
            .WithMany()
            .HasForeignKey(x => x.PromotionVoucherId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<UserVoucher>()
            .WithMany()
            .HasForeignKey(x => x.UserVoucherId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PromotionCoupon>()
            .WithMany()
            .HasForeignKey(x => x.PromotionCouponId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.LastReason).HasMaxLength(500);

        // Mỗi promotion chỉ giữ chỗ 1 lần cho 1 order
        builder.HasIndex(x => new { x.OrderId, x.PromotionId }).IsUnique();
        builder.HasIndex(x => x.Status);
    }
}

public class PromotionUsageReservationItemConfiguration
    : IEntityTypeConfiguration<PromotionUsageReservationItem>
{
    public void Configure(EntityTypeBuilder<PromotionUsageReservationItem> builder)
    {
        builder.HasOne(x => x.Reservation)
            .WithMany(x => x.Items)
            .HasForeignKey(x => x.PromotionUsageReservationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<OrderItem>()
            .WithMany()
            .HasForeignKey(x => x.OrderItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.PromotionUsageReservationId, x.OrderItemId }).IsUnique();
    }
}

public class PromotionUsageEventConfiguration
    : IEntityTypeConfiguration<PromotionUsageEvent>
{
    public void Configure(EntityTypeBuilder<PromotionUsageEvent> builder)
    {
        builder.HasOne<PromotionUsageReservation>()
            .WithMany(x => x.Events)
            .HasForeignKey(x => x.PromotionUsageReservationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
    }
}
