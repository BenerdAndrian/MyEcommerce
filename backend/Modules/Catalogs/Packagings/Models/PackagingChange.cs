public class PackagingChange
{
    public PackagingChangeType Type { get; set; }

    public int ProductVariantId { get; set; }

    public int PackagingSpecId{set;get;}

    public int? ProductId { get; set; }

    public PackagingSnapshot? OldValue { get; set; }

    public PackagingSnapshot? NewValue { get; set; }

    public string? Message { get; set; }
}
