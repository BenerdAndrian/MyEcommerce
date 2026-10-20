public class GiftedItem
{
    public int ProductId { set; get; }
    public int ProductVariantId { set; get; }
    public string? PrimaryImageUrl{set;get;} 
    public int Quantity { set; get; }
    // false = quà đã hết hàng: đơn vẫn đặt được nhưng không kèm quà này (user s15). Kiểm theo tổng tồn khả dụng
    // mọi kho; lúc đặt hàng phân bổ theo kho giao thật (OrderService.AllocateGifts) nên vẫn có thể bị bỏ.
    public bool IsAvailable { set; get; } = true;
    public string? Note { set; get; }
}