public class CheckoutItemDto
{
    public int Quantity{set;get;}
    // s15r: add-on chọn khi "mua ngay" (tùy chọn)
    public List<AddOnSelectionInput> AddOns{set;get;} = [];
    // 1d-online: tùy chọn chế biến (chỉ cần lựa chọn khác mặc định)
    public List<int>? ModifierOptionIds{set;get;}
}