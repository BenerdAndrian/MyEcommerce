public class RemoveCartItemRequest
{
    public List<int> SelectedCartItemIds { get; set; } = [];

    public List<PromotionImplementation> Implementations { get; set; } = [];
}
