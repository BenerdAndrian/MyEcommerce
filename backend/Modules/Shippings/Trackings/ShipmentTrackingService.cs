using AutoMapper;

public class ShipmentTrackingService
    : IShipmentTrackingService
{
    private readonly IShipmentRepository
        _shipmentRepository;

    private readonly IShipmentTrackingEventsRepository
        _shippingTrackingEventsRepository;

    private readonly IMapper _mapper;

    public ShipmentTrackingService(
        IShipmentRepository shipmentRepository,
        IShipmentTrackingEventsRepository shippingTrackingEventsRepository,
        IMapper mapper)
    {
        _shipmentRepository =
            shipmentRepository;

        _shippingTrackingEventsRepository =
            shippingTrackingEventsRepository;

        _mapper = mapper;
    }

    public async Task<List<ShipmentTrackingEvent>>
        GetAllShippingTrackingEventsAsync(
            int shipmentId)
    {
        var shipment =
            await _shipmentRepository
                .GetByIDAsync(shipmentId);

        if (shipment == null)
        {
            throw new NotFoundException(
                "Không tìm thấy shipment.");
        }

        var trackingEvents =
            await _shippingTrackingEventsRepository
                .GetByShipmentIdAsync(shipmentId);

        return _mapper.Map<
            List<ShipmentTrackingEvent>>(
                trackingEvents);
    }
}