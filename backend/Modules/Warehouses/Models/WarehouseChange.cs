public class WarehouseChange
{
    public WarehouseChangeType Type { get; set; }

    public int WarehouseId { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}