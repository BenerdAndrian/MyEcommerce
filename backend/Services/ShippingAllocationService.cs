public class ShippingAllocationService : IShippingAllocationService
{
    public ShippingAllocationService(){}
    //đây là một orchestrate service, nên trả và nhận dto hoặc model nghiệp vụ thay vì nhận/trả entity
     public async Task FindBestShipmentAllocationAsync(List<OrderItemDto> items,int shippingMethodId,string shippingAddress)
    {
        var shippingMethod =await _shipmentMethodRepository.GetByIDAsync(shippingMethodId);
        if(shippingMethod == null) throw new NotFoundException("Không tìm thấy phương thức vận chuyển");
        var fullfillmentPlan = await _warehouseAllocationService.GenerateFullfillmentPlanAsync(items);
        var shippingRates = _shippingService.GetShippingRatesAsync(fullfillmentPlan,shippingMethod.Name,shippingAddress);
        var bestOption = await FindBestShipmentSolutionAsync(shippingRates);
        return bestOption; //trả về các shipment/split shipments tối ưu đi kèm cùng với các warehouse
    }

   
}