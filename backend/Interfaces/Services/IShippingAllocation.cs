public interface IShippingAllocationService
{
   // Task<List<int>> GetAvailableWarehousesAsync(List<OrderItemDto> Items);
   Task FindBestShipmentAllocationAsync(List<OrderItemDto> items,int shippingMethodId,string shippingAddress);
}