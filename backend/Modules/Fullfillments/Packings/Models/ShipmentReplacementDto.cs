public class ShipmentReplacementDto
{
    public int OrderId { get; set; }

    public int OrderWarehouseId { get; set; }

    public int ShipmentId { get; set; }

    public string? WarehouseName { get; set; }

    public string? ShippingProvider { get; set; }

    public LabelPurchaseStatus
        LabelPurchaseStatus { get; set; }

    public string? Reason { get; set; }
}