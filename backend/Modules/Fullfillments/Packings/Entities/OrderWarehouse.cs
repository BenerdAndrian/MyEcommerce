using es;

public class OrderWarehouse : Entity
{
    public int OrderId { get; set; }
    public virtual Order Order { get; set; }

    public int WarehouseId { get; set; }
    public virtual Warehouse Warehouse { get; set; }

    // Allocation
    public int TotalQuantity { get; set; }

    // Fulfillment
    public OrderWarehouseStatus Status { get; set; }

    // Shipping summary
    
    public decimal CheckoutShippingCost { get; set; }
    public decimal ActualShippingCost { get; set; }

    // Optional summary
    public int ShipmentCount { get; set; }
    public int ParcelCount { get; set; }

    // Operational note
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public virtual ICollection<OrderWarehouseItem> Items { get; set; }
    public virtual ICollection<OrderWarehouseShipment> Shipments { get; set; }
}