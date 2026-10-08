using Ecommerce.Application.Features.Shipping.Allocation.Models;

public interface IWarehouseAllocationService
{
    Task<List<List<FullFillWarehouse>>>
        GenerateFulfillmentPlanAsync(
            List<OrderItemDto> items);
}