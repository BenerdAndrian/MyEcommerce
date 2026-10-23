public record OrderItemCommand
{
    public int ProductVariantId { init; get; }
    public int Quantity { init; get; }
    // s15r: add-on đổi quy cách đóng gói của dòng
    public List<int> PackagingAddOnIds { init; get; } = [];
}