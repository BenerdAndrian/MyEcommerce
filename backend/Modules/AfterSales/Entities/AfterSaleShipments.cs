public class AfterSaleShipment
{
    public int AfterSaleId{set;get;}
    public virtual AfterSales AfterSale{set;get;}
    public int OrderWarehouseShipmentId{set;get;}
    public virtual OrderWarehouseShipment OrderWarehouseShipment{set;get;}
    
    public ShippingType ShippingType{set;get;}
}