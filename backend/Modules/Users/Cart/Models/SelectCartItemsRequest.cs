public class SelectCartItemsRequest
{
    // Id các CartItem đang được chọn; số lượng được lấy lại từ DB.
    public List<int> CartItemIds { get; set; } = [];

    public List<PromotionImplementation> Implementations { get; set; } = [];
}
