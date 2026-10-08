public class PackagingReconcileResult
{
    public int ProductVariantId { get; set; }

    public bool IsChanged { get; set; }

    public List<PackagingChange> Changes { get; set; } = [];

    public PackagingSnapshot? CurrentPackaging { get; set; }
}