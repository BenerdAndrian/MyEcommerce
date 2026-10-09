
public interface IWarehouseAllocationService
{
    Task<List<List<FullFillWarehouse>>>
        GenerateFullfillmentPlanAsync(
            List<OrderItemDto> items);
}