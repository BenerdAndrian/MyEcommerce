public class PromotionTargetItem
{

    public int ProductId { get; set; }

    public int ProductVariantId { get; set; }

    public int CategoryId { get; set; }

    public List<int> TagIds { get; set; } = [];

    public decimal Quantity { get; set; }
}

