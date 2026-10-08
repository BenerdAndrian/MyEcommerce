public class ShippingChange
{
    public ShippingChangeType Type { get; set; }

    public int? WarehouseId { get; set; }

    public int? ShipmentNumber { get; set; }

    public int? ShippingMethodId { get; set; }

    public string? ShippingCode { get; set; }

    public decimal? OldRate { get; set; }

    public decimal? NewRate { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}