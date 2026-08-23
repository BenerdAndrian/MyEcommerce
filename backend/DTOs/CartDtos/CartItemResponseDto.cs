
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
}

public class CartItemOptionDto
{
    public string OptionName { get; set; } = string.Empty;
    public string OptionValue { get; set; } = string.Empty;
}