public class LogisticReturnData
{
    public Warehouse Warehouse{set;get;}
    public UserAddress UserAddress{set;get;}

    public string LabelUrl{set;get;}
    

    public List<ShippingRateResponse>? AvailableRates { get; set; }

    // Rate đã thực sự mua label
    public PurchasedShippingRateDto? PurchasedRate { get; set; }
    
    public ReturnItem Item{set;get;} =null!;

}

public class ReturnItem
{
    public int OrderId{set;get;}
    public int ProductVariantId{set;get;}
    public int ReturnQuantity{set;get;}
}