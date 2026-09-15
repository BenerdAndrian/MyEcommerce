public class VoucherChange
{
    public CheckoutChangeType Type { get; set; }

    public int VoucherId { get; set; }

    public int PromotionId { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}