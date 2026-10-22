using AutoMapper;
using es;

public class ShippingMethodService
    : IShippingMethodService
{
    private readonly IShipmentMethodRepository
        _shipmentMethodRepository;

    private readonly IMapper _mapper;
    private readonly IUnitOfWork _unitOfWork;

    public ShippingMethodService(
        IShipmentMethodRepository shipmentMethodRepository,
        IMapper mapper,
        IUnitOfWork unitOfWork)
    {
        // Trước s12: bật/tắt chỉ gọi UpdateAsync (không lưu) → không có tác dụng
        _unitOfWork = unitOfWork;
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

        await _unitOfWork.SaveChangesAsync();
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

        await _unitOfWork.SaveChangesAsync();
    }
}
