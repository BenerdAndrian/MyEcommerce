using AutoMapper;


namespace Ecommerce.Application.Features.Shipping.Shipments;

public class ShipmentService : IShipmentService
{
    private readonly IOrderWarehouseShipmentRepository
        _orderWarehouseShipmentRepository;

    private readonly IMapper _mapper;

    public ShipmentService(
        IOrderWarehouseShipmentRepository
            orderWarehouseShipmentRepository,
        IMapper mapper)
    {
        _orderWarehouseShipmentRepository =
            orderWarehouseShipmentRepository;

        _mapper = mapper;
    }

    public async Task<List<Shipment>>
        GetOrderShipmentsAsync(int orderId)
    {
        var shipments =
            await _orderWarehouseShipmentRepository
                .GetByOrderIdAsync(orderId);

        if (shipments == null)
        {
            throw new NotFoundException(
                "Không tìm thấy shipment của đơn hàng.");
        }

        return _mapper.Map<List<Shipment>>(shipments);
    }
   
}