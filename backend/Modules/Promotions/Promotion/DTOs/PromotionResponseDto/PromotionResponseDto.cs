public class PromotionResponseDto
{
    public int PromotionId { set; get; }
    public string PromotionCode { set; get; } = null!;
    public string PromotionName { set; get; } = null!;
    public string? Description { set; get; } = null!;
    public int UsedCount{set;get;} 
    public DateTime CreatedAt { set; get; }
    // Danh sách quản trị: trạng thái, thời gian, ưu tiên, kênh, giới hạn (trước đây phải mở từng khuyến mãi mới biết)
    public bool IsActive { set; get; }
    public DateTime StartedAt { set; get; }
    public DateTime? EndedAt { set; get; }
    public int Priority { set; get; }
    public bool IsStackable { set; get; }
    public bool IsUserAppliedPromotion { set; get; }
    // Khuyến mãi cần mã nhưng chưa có voucher / coupon nào dùng được → không ai được hưởng (màn quản trị cảnh báo)
    public bool NeedsActiveCode { set; get; }
    public PromotionChannels Channels { set; get; }
    public int? UsageLimit { set; get; }
}