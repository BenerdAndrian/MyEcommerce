public class ProductVariantResponseDto
{
    public int ProductVariantID { get; set; }

    public int ProductID { get; set; }

    public string SKU { get; set; } = null!;

    public decimal Price { get; set; }

    public int SoldQuantity{set;get;}

    public List<int> OptionValues { get; set; } = new();
}