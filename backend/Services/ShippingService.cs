using AutoMapper;
using es;
using Microsoft.AspNetCore.Http.HttpResults;

public class ShippingService : IShippingService
{
    // private readonly ICollection<IShipmentProvider> _shipmentProvider;
    private readonly IShipmentRepository _shipmentRepository;
    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    // private readonly IShippingAllocationService _shippingAllocationService;
    private readonly IShipmentProviderRepository _shippingProviderRepository;
    private readonly IShipmentTrackingEventsRepository _shippingTrackingEventsRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IMapper _mapper;
    public ShippingService(
         IShipmentRepository shipmentRepository
   , IShipmentMethodRepository shipmentMethodRepository
   , IShipmentProviderRepository shippingProviderRepository
   , IShipmentTrackingEventsRepository shippingTrackingEventsRepository
   , IOrderRepository orderRepository
   , IMapper mapper
    )
    {
        _shipmentRepository = shipmentRepository;
        _shipmentMethodRepository = shipmentMethodRepository;
        _shippingProviderRepository = shippingProviderRepository;
        _shippingTrackingEventsRepository = shippingTrackingEventsRepository;
        _orderRepository = orderRepository;
        _mapper = mapper;
    }

    public async Task CreateShipmentRecord(Shipment shipment)
    {

    }

    public async Task GetShippingRatesAsync(List<List<PartialFullFillWarehouse>> fullfillMentPlan, string shippingMethod, string shippingAddress)
    {
        //gọi api GHTK, FedEx, ViettelPost địa chỉ các tổ hợp warehouse - địa chỉ user
        //lấy data về, chuẩn hóa dữ liệu cần thiết
        //áp dụng rule tìm best option
        //return bestoption
    }

    public async Task<List<ShippingMethodResponseDto>> GetAllShippingMethods()
    {
        var shippings = await _shipmentMethodRepository.GetAllAsync();
        return _mapper.Map<List<ShippingMethodResponseDto>>(shippings);
    }

    // public async Task<ShippingRatesDto> SelectShippingMethod(ShippingMethodSelectionDto dto, int methodId)
    // {
    //     var shippingRates = await _shippingAllocationService.AllocatingShipment(dto.Items,methodId,dto.ShippingAddress);
    //     //gửi trả về data shipping method, shipping fee, estimated time, warehouse tương ứng với từng orderitem
    //     return _mapper.Map<ShippingRatesDto>(shippingRates)

    // }

    public async Task<List<Shipment>> GetOrderShipmentsAsync(int orderId)
    {
        var order = await _orderRepository.GetByIDAsync(orderId);
        if (order == null) throw new NotFoundException("Không tìm thấy đơn đặt hàng.");
        var shipments = await _shipmentRepository.GetByOrderId(orderId);
        return _mapper.Map<List<Shipment>>(shipments);
    }

    public async Task UpdateShippingMethodActive(int shippingMethodId)
    {
        var shipmentMethod = await _shipmentMethodRepository.GetByIDAsync(shippingMethodId);
        if (shipmentMethod == null) throw new NotFoundException("Không tìm thấy phương thức thanh toán này để cập nhật.");
        if (shipmentMethod?.isActive == true) throw new BadRequestException("Lỗi phương thức vận chuyển này hiện đang active.");
        shipmentMethod?.isActive = true;
    }

    public async Task UpdateShippingMethodDeActive(int shippingMethodId)
    {
        var shipmentMethod = await _shipmentMethodRepository.GetByIDAsync(shippingMethodId);
        if (shipmentMethod == null) throw new NotFoundException("Không tìm thấy phương thức thanh toán này để cập nhật.");
        if (shipmentMethod?.isActive == false) throw new BadRequestException("Lỗi phương thức vận chuyển này hiện đang deActive.");
        shipmentMethod?.isActive = false;
    }

    public async Task UpdateShippingProviderActive(int shippingProviderId)
    {
        var ShippingProvider = await _shippingProviderRepository.GetByIDAsync(shippingProviderId);
        if (ShippingProvider == null) throw new NotFoundException("Không tìm thấy đơn vị vận chuyển này để cập nhật.");
        if (ShippingProvider?.IsActive == true) throw new BadRequestException("Lỗi đơn vị vận chuyển này hiện đang Active.");
        ShippingProvider?.IsActive = true;
    }

    public async Task UpdateShippingProviderDeActive(int shippingProviderId)
    {
        var ShippingProvider = await _shippingProviderRepository.GetByIDAsync(shippingProviderId);
        if (ShippingProvider == null) throw new NotFoundException("Không tìm thấy đơn vị vận chuyển này để cập nhật.");
        if (ShippingProvider.IsActive == false) throw new BadRequestException("Lỗi đơn vị vận chuyển này hiện đang deActive.");
        ShippingProvider?.IsActive = false;
    }

    public async Task<List<ShipmentProviderResponseDto>> GetAllShippingProviders()
    {
        var shippingProviders = await _shippingProviderRepository.GetAllAsync();
        return _mapper.Map<List<ShipmentProviderResponseDto>>(shippingProviders);

    }

    public async Task<List<ShipmentTrackingEvent>> GetAllShippingTrackingEvents(int shipmentId)
    {

        var shipment = await _shipmentRepository.GetByIDAsync(shipmentId);
        if (shipment == null) throw new NotFoundException("Không tìm thấy shipment.");
        var shippingTrackingEvents = await _shippingTrackingEventsRepository.GetByIDAsync(shipmentId);
        return _mapper.Map<List<ShipmentTrackingEvent>>(shippingTrackingEvents);

    }

    // public async Task GetShipmentDetailByShipmentId(int shipmentId)
    // {

    // }
}