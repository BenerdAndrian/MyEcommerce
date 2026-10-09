public class PackagingReconcileInputSnapshot
{
    public int ProductVariantId { get; set; }

    public PackagingSnapshot CheckoutPackaging { get; set; }
        = null!;
}

public class PackagingSnapshot
{
    public int PackagingSpecId{set;get;}
    public decimal Weight { get; set; }

    public decimal Length { get; set; }

    public decimal Width { get; set; }

    public decimal Height { get; set; }
}