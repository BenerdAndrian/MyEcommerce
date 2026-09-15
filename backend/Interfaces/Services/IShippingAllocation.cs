public interface IShippingAllocationService
{
   // Task<List<int>> GetAvailableWarehousesAsync(List<OrderItemDto> Items);
    Task<List<BestWarehouseAllocation>> FindBestShipmentAllocationAsync(
        List<OrderItemDto> items,
        UserAddress userAddress);
}