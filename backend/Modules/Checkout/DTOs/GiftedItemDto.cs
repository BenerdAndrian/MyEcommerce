public class GiftedItem
{
    public int ProductId { set; get; }
    public int ProductVariantId { set; get; }
    public string? PrimaryImageUrl{set;get;} 
    public int Quantity { set; get; }
    // Hiển thị ở checkout: tên quà + phiên bản (engine chọn theo tồn) + khuyến mãi đã tặng
    public string? ProductName { set; get; }
    public string? VariantLabel { set; get; }
    public int PromotionId { set; get; }
    public string? PromotionName { set; get; }
    // false = quà đã hết hàng: đơn vẫn đặt được nhưng không kèm quà này (user s15). Kiểm theo tổng tồn khả dụng
    // mọi kho; lúc đặt hàng phân bổ theo kho giao thật (OrderService.AllocateGifts) nên vẫn có thể bị bỏ.
    public bool IsAvailable { set; get; } = true;
    public string? Note { set; get; }
}