// GET api/vouchers/me: voucher khách đang sở hữu. IsUsable/UnusableReason dùng đúng luật khi áp ở checkout
// (VoucherService.GetUnusableReason) → FE không phải tự đoán.
public class MyVoucherDto
{
    public int UserVoucherId { get; set; }
    public int VoucherId { get; set; }
    public string VoucherCode { get; set; } = null!;
    public string VoucherName { get; set; } = null!;
    public string Description { get; set; } = "";
    public int PromotionId { get; set; }
    public string? PromotionName { get; set; }
    public DateTime StartedAt { get; set; }
    // Hạn của voucher (chương trình) và hạn riêng của bản phát cho user
    public DateTime? EndedAt { get; set; }
    public DateTime? ExpiredAt { get; set; }
    public DateTime IssuedAt { get; set; }
    public bool IsUsed { get; set; }
    public DateTime? UsedAt { get; set; }
    public bool IsUsable { get; set; }
    public string? UnusableReason { get; set; }
}
