public record OrderItemCommand
{
    public int ProductVariantId { init; get; }
    public int Quantity { init; get; }
}