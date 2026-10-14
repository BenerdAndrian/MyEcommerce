// Chỉ điền đúng 1 trong các Id; TargetType được suy ra từ Id đó.
public class CreatePromotionTargetDto
{
    public int? ProductVariantId { get; set; }

    public int? ProductId { get; set; }

    public int? CategoryId { get; set; }

    public int? TagId { get; set; }
}