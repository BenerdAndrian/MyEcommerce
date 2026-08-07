public class ProductVariantResponseDto
{
    public int ProductVariantID { get; set; }

    public int ProductID { get; set; }

    public string SKU { get; set; } = null!;

    public decimal Price { get; set; }

    public List<string> OptionValues { get; set; } = new();
}