public class FullFillWarehouse
{
    public WarehouseResponseDto Warehouse{set;get;} = null!;
    public List<OrderItemAvailable> OrderItemAvailables{set;get;}=[];
    
}
public class FullFillWarehouseWithUserAddressIntegrated
{
    public WarehouseResponseDto Warehouse{set;get;} = null!;
    public UserAddressResponseDto UserAddress{set;get;} = null!;
    public List<OrderItemAvailable> OrderItemAvailables{set;get;}=null!;
    
} 
  