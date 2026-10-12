public class UserAppliedPromotionCache
{
    public int PromotionId { get; set; }

    public int? VoucherId { get; set; }

    public int? CouponId { get; set; }

    public string Code { get; set; } = null!;

    // Voucher information
    public string? VoucherName { get; set; }

    public string? VoucherCode { get; set; }

    public string? Description { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime EndedAt { get; set; }

    public int ValidTimeDays { get; set; }

    public bool IsActive { get; set; }

    public int UsedCount { get; set; }

    public int? ReserveQuantity { get; set; }

    public int? UsageLimit { get; set; }

    // Promotion snapshots
    public List<PromotionTargetSnapshotCache>
        PromotionTargetSnapshotCaches { get; set; } = [];

    public List<PromotionRuleSnapshotCache>
        PromotionRuleSnapshotCaches { get; set; } = [];

    public List<PromotionRewardSnapshotCache>
        PromotionRewardSnapshotCaches { get; set; } = [];
}