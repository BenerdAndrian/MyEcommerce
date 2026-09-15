public class VoucherReconcileInput
{
    public int VoucherId { get; set; }
    public int PromotionId { get; set; }
    public string Code { get; set; } = null!;
}