
    public class CheckoutProductUpdate
{
    public int ProductId { get; set; }

    public int ProductVariantId { get; set; }

    public string ProductName { get; set; } = null!;

    public string SKU { get; set; } = null!;

    public decimal UnitPrice { get; set; }

    public bool IsRequiredSeparateParcel { get; set; }

    public List<OptionValueDto> OptionValues { get; set; } = [];

    public string PrimaryProductImage { get; set; } = null!;
}
