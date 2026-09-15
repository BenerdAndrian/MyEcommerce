using es;

public class WarehouseShippingMethod : Entity
{
    public int WarehouseId{set;get;}
    public virtual Warehouse Warehouse{set;get;} = null!;
    public int ShippingMethodId{set;get;}
    public virtual ShippingMethod ShippingMethod{set;get;} = null!;
    public bool IsActive{set;get;}
}