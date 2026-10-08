public class ProductVariantInOrder
{
    public int ProductVariantId { get; set; }

    public int ProductID { get; set; }

    public string SKU { get; set; } = null!;

    public decimal Price { get; set; }

    public ParcelClassification Classifications{set;get;}

    public PackagingSpec? PackagingSpec { get; set; }

    public bool IsRequiredSeparateParcel { get; set; }

    public int Quantity { get; set; }
}