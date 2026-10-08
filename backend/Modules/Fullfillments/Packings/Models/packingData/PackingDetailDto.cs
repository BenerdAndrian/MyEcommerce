

public class PackingDetailDto
{
    public int OrderWarehouseId { get; set; }

    public int OrderId { get; set; }

    public int WarehouseId { get; set; }
    public string WarehouseName{set;get;}

    public int TotalQuantity { get; set; }

    public decimal CheckoutShippingCost { get; set; }

    public decimal ActualShippingCost { get; set; }

    public int ShipmentCount { get; set; }

    public int ParcelCount { get; set; }

    public string? Note { get; set; }

    public OrderWarehouseStatus Status{set;get;}
    public List<OrderWarehouseItemDto> AllocatedItems { get; set; } = [];

    public List<PackingItemDto> PackedItems { get; set; } = [];

    public List<OrderWarehouseItemDto> RemainingItems{set;get;} = [];

    public List<ShipmentSummaryDto> Shipments { get; set; } = [];
}