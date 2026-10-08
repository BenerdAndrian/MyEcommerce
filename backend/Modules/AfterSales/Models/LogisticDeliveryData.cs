public class LogisticDeliveryData
{
     public List<Warehouse> Warehouses{set;get;}
    public UserAddress UserAddress{set;get;}

    public string LabelUrl{set;get;}
    

    public List<ShippingRateResponse>? AvailableRates { get; set; }

    // Rate đã thực sự mua label
    public PurchasedShippingRateDto? PurchasedRate { get; set; }
    
    public DeliveryItem Item{set;get;} =null!;
}

public class DeliveryItem
{
    public int ProductVariantId{set;get;}
    public int DeliveryQuantity{set;get;}
}