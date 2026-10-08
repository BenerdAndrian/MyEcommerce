using AutoMapper;

public class ShippingMethodService
    : IShippingMethodService
{
    private readonly IShipmentMethodRepository
        _shipmentMethodRepository;

    private readonly IMapper _mapper;

    public ShippingMethodService(
        IShipmentMethodRepository shipmentMethodRepository,
        IMapper mapper)
    {
        _shipmentMethodRepository =
            shipmentMethodRepository;

        _mapper = mapper;
    }

    public async Task<List<ShippingMethodResponseDto>>
        GetAllShippingMethodsAsync()
    {
        var shippingMethods =
            await _shipmentMethodRepository
                .GetAllAsync();

        return _mapper.Map<
            List<ShippingMethodResponseDto>>(
                shippingMethods);
    }

    public async Task
        UpdateShippingMethodActiveAsync(
            int shippingMethodId)
    {
        var shippingMethod =
            await _shipmentMethodRepository
                .GetByIdAsync(
                    shippingMethodId);

        if (shippingMethod == null)
        {
            throw new NotFoundException(
                "Không tìm thấy phương thức vận chuyển.");
        }

        if (shippingMethod.IsActive)
        {
            throw new BadRequestException(
                "Phương thức vận chuyển này hiện đang active.");
        }

        shippingMethod.IsActive = true;

        await _shipmentMethodRepository
            .UpdateAsync(shippingMethod);
    }

    public async Task
        UpdateShippingMethodDeActiveAsync(
            int shippingMethodId)
    {
        var shippingMethod =
            await _shipmentMethodRepository
                .GetByIdAsync(
                    shippingMethodId);

        if (shippingMethod == null)
        {
            throw new NotFoundException(
                "Không tìm thấy phương thức vận chuyển.");
        }

        if (!shippingMethod.IsActive)
        {
            throw new BadRequestException(
                "Phương thức vận chuyển này hiện đang deactive.");
        }

        shippingMethod.IsActive = false;

        await _shipmentMethodRepository
            .UpdateAsync(shippingMethod);
    }
}