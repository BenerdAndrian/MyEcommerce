using AutoMapper;

public class ShippingProviderService
    : IShippingProviderService
{
    private readonly IShipmentProviderRepository
        _shippingProviderRepository;

    private readonly IMapper _mapper;

    public ShippingProviderService(
        IShipmentProviderRepository shippingProviderRepository,
        IMapper mapper)
    {
        _shippingProviderRepository =
            shippingProviderRepository;

        _mapper = mapper;
    }

    public async Task<List<ShipmentProviderResponseDto>>
        GetAllShippingProvidersAsync()
    {
        var shippingProviders =
            await _shippingProviderRepository
                .GetAllAsync();

        return _mapper.Map<
            List<ShipmentProviderResponseDto>>(
                shippingProviders);
    }

    public async Task
        UpdateShippingProviderActiveAsync(
            int shippingProviderId)
    {
        var shippingProvider =
            await _shippingProviderRepository
                .GetByIdAsync(
                    shippingProviderId);

        if (shippingProvider == null)
        {
            throw new NotFoundException(
                "Không tìm thấy đơn vị vận chuyển.");
        }

        if (shippingProvider.IsActive)
        {
            throw new BadRequestException(
                "Đơn vị vận chuyển này hiện đang active.");
        }

        shippingProvider.IsActive = true;

        await _shippingProviderRepository
            .UpdateAsync(shippingProvider);
    }

    public async Task
        UpdateShippingProviderDeActiveAsync(
            int shippingProviderId)
    {
        var shippingProvider =
            await _shippingProviderRepository
                .GetByIdAsync(
                    shippingProviderId);

        if (shippingProvider == null)
        {
            throw new NotFoundException(
                "Không tìm thấy đơn vị vận chuyển.");
        }

        if (!shippingProvider.IsActive)
        {
            throw new BadRequestException(
                "Đơn vị vận chuyển này hiện đang deactive.");
        }

        shippingProvider.IsActive = false;

        await _shippingProviderRepository
            .UpdateAsync(shippingProvider);
    }
}