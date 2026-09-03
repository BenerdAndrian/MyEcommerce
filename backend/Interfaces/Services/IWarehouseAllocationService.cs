public interface IWarehouseAllocationService
{
    Task<List<List<FullFillWarehouse>>> GenerateFullfillmentPlanAsync(List<OrderItemDto> items);
    Task<List<List<FullFillWarehouse>>> partialStockWarehouseGroup(List<FullFillWarehouse> partialFullFillWarehouses, List<OrderItemDto> items);
    Task<List<List<FullFillWarehouse>>> WarehouseGrouping(
      int startIndex,
      List<FullFillWarehouse> warehouses,
      List<FullFillWarehouse> currentGroup);
    Task<List<FullFillWarehouse>> FindWarehouseWithPartialStockAsync(List<OrderItemDto> Items);
    Task<List<List<FullFillWarehouse>>> FindWarehousesWithFullStockAsync(List<OrderItemDto> Items);
}