namespace Ecommerce.Application.Features.Shipping.Shipments;

public class ShipmentService : IShipmentService
{
    private readonly IOrderWarehouseShipmentRepository
        _orderWarehouseShipmentRepository;

    public ShipmentService(
        IOrderWarehouseShipmentRepository
            orderWarehouseShipmentRepository)
    {
        _orderWarehouseShipmentRepository =
            orderWarehouseShipmentRepository;
    }

    public async Task<List<ShipmentSummaryDto>>
        GetOrderShipmentsAsync(int orderId)
    {
        var shipments =
            await _orderWarehouseShipmentRepository
                .GetByOrderIdAsync(orderId);

        return shipments
            .Select(x => new ShipmentSummaryDto
            {
                Id = x.Id,
                Status = x.Status,
                ShippingMethod =
                    x.FulfillmentShippingMethodName
                    ?? x.CheckoutShippingMethodName,
                CheckoutShippingCost = x.CheckoutShippingCost,
                ActualShippingCost = x.ActualShippingRate ?? 0,
                ParcelCount = x.Parcels.Count,
                ItemQuantity = x.Parcels
                    .SelectMany(p => p.ParcelItems)
                    .Sum(i => i.Quantity)
            })
            .ToList();
    }
}
