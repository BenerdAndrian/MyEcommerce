public class InventoryChange
{
    public InventoryChangeType Type { get; set; }

    public int ProductVariantId { get; set; }

    public int WarehouseId { get; set; }

    public object? OldValue { get; set; }

    public object? NewValue { get; set; }

    public string? Message { get; set; }
}