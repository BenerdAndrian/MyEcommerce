public class CheckoutItemDto
{
    public int Quantity{set;get;}
    // s15r: add-on chọn khi "mua ngay" (tùy chọn)
    public List<AddOnSelectionInput> AddOns{set;get;} = [];
}