public class PromotionResponseDto
{
    public int PromotionId { set; get; }
    public string PromotionCode { set; get; } = null!;
    public string PromotionName { set; get; } = null!;
    public string? Description { set; get; } = null!;
    public int UsedCount{set;get;} 
    public DateTime CreatedAt { set; get; }
}