public interface IShippingAllocationService
{
   // Task<List<int>> GetAvailableWarehousesAsync(List<OrderItemDto> Items);
   Task AllocatingShipment(List<OrderItemDto> items,int shippingMethodId,string shippingAddress);
}