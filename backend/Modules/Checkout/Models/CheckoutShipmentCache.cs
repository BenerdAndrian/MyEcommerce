using es;

public class CheckoutShipmentCache
{
     public int ProductVariantId { get; set; }

    public int Quantity { get; set; }

    public bool IsSplitShipment { get; set; }
    
    //sp bị chia ra theo các shipment của một wh
    public List<ItemShipmentDto> Shipments { get; set; } = [];

    //shipment tổng hợp của 1 sp ở 1 warehouse
    public List<ItemShippingMethodDto> ShippingMethods { get; set; } = [];
}
