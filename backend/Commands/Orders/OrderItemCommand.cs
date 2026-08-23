public record OrderItemCommand
{
    public int productVariantId { init; get; }
    public int Quantity { init; get; }
}