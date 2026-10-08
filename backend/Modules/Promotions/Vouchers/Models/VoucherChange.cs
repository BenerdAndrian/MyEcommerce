public class VoucherChange
{
    public VoucherChangeType Type { get; set; }

    public int PromotionVoucherId { get; set; }

    public int PromotionId { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}