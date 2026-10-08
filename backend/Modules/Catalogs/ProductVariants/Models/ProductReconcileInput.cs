public class ProductReconcileInput
{
    public int ProductVariantId { get; set; }

    public int ProductId { get; set; }

    public decimal UnitPrice { get; set; }

    public string SKU { get; set; } = null!;

    public List<OptionValueSnapshot> OptionValues { get; set; } = [];

    public bool IsRequiredSeparateParcel { get; set; }
}

public class OptionValueSnapshot
{
    public int OptionId { get; set; }

    public int OptionValueId { get; set; }

    public string OptionName { get; set; } = null!;

    public string OptionValueName { get; set; } = null!;
}