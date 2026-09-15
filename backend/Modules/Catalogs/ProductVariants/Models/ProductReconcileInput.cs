public class ProductReconcileInput
{
    public int ProductId { set; get; }
    public int ProductVariantId { set; get; }
    public string ProductName { set; get; } = null!;
    public string SKU{set;get;} = null!;
    public List<OptionValueDto> OptionValues { set; get; } = new();
    public decimal UnitPrice { set; get; }
    public bool IsRequireSeparateParcel{set;get;}

}