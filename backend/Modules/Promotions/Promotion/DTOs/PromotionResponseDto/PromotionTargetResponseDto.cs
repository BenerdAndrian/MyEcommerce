public class PromotionTargetResponseDto
{
    public int PromotionTargetId { get; set; }

    public PromotionTargetType TargetType { get; set; }

    public int? ProductVariantId { get; set; }

    public int? ProductId { get; set; }

    public string? ProductName { get; set; }

    public int? CategoryId { get; set; }

    public string? CategoryName { get; set; }

    public int? TagId { get; set; }

    public string? TagName { get; set; }
}
