public class PromotionContextItem
{
    public int ProductId { get; set; }

    public int ProductVariantId { get; set; }

    public int CategoryId { get; set; }

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public List<int> TagIds { get; set; } = [];
}