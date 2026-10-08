public class VoucherReconcileInput
{
    public int PromotionVoucherId { get; set; }

    public int PromotionId { get; set; }

    public string VoucherName { get; set; } = null!;

    public string VoucherCode { get; set; } = null!;

    public string Description { get; set; } = null!;

    public DateTime StartedAt { get; set; }

    public DateTime? EndedAt { get; set; }

    public TimeSpan? ValidTimeDays { get; set; }

    public bool IsActive { get; set; }

    public int UsedCount { get; set; }

    public int ReserveQuantity { get; set; }

    public int UsageLimit { get; set; }
}