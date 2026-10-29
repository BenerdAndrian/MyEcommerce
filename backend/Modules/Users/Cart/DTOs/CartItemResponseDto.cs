
public class CartItemResponseDto
{
    public int CartItemID { get; set; }
    public int ProductVariantID { get; set; }
    public int Quantity { get; set; }

    public int ProductID { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string? ImageUrl { get; set; }

    public List<CartItemOptionDto> Options { get; set; } = new();

    public decimal Subtotal { get; set; }

    // s15r: add-on của dòng (giá hiện tại) + tổng tiền add-on; AddOnWarning khi lựa chọn đã lưu không còn hợp lệ
    public List<CheckoutItemAddOn> AddOns { get; set; } = [];
    public decimal AddOnAmount { get; set; }
    public string? AddOnWarning { get; set; }

    // s15v 1d-online: tùy chọn chế biến của dòng ("Nhóm: Lựa chọn")
    public List<int> ModifierOptionIds { get; set; } = [];
    public List<string> Modifiers { get; set; } = [];
}

public class CartItemOptionDto
{
    public string OptionName { get; set; } = string.Empty;
    public string OptionValue { get; set; } = string.Empty;
}