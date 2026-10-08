public class PackagingReconcileInput
{
    public int ProductVariantId { get; set; }

    public PackagingSnapshot CheckoutPackaging { get; set; }
        = null!;
}

public class PackagingSnapshot
{
    public decimal Weight { get; set; }

    public decimal Length { get; set; }

    public decimal Width { get; set; }

    public decimal Height { get; set; }
}