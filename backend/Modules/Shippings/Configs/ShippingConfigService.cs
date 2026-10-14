using es;
using Microsoft.EntityFrameworkCore;

public interface IShippingConfigService
{
    Task<ShippingLimitsResponseDto> GetLimitsAsync();

    Task<ShippingLimitsResponseDto> SetParcelLimitsAsync(ParcelLimitsDto dto, CancellationToken cancellationToken = default);

    Task<ShippingLimitsResponseDto> SetOversizedLimitsAsync(OversizedLimitsDto dto, CancellationToken cancellationToken = default);

    Task<List<WarehouseShippingMethodDto>> GetWarehouseMethodsAsync(int warehouseId);

    Task<WarehouseShippingMethodDto> SetWarehouseMethodAsync(
        int warehouseId,
        int shippingMethodId,
        bool isActive,
        CancellationToken cancellationToken = default);
}

// Admin nhập cấu hình checkout/đóng gói cần (không có giá trị mặc định trong code: giới hạn parcel,
// ngưỡng oversized và phương thức mỗi kho là quyết định nghiệp vụ). Chỉ kiểm tra tính hợp lệ chung.
public class ShippingConfigService : IShippingConfigService
{
    private readonly IParcelSystemConfigRepository _parcelSystemConfigRepository;
    private readonly IShippingSystemConfigRepository _shippingSystemConfigRepository;
    private readonly IWarehouseShippingMethodRepository _warehouseShippingMethodRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IShipmentMethodRepository _shipmentMethodRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public ShippingConfigService(
        IParcelSystemConfigRepository parcelSystemConfigRepository,
        IShippingSystemConfigRepository shippingSystemConfigRepository,
        IWarehouseShippingMethodRepository warehouseShippingMethodRepository,
        IWarehouseRepository warehouseRepository,
        IShipmentMethodRepository shipmentMethodRepository,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _parcelSystemConfigRepository = parcelSystemConfigRepository;
        _shippingSystemConfigRepository = shippingSystemConfigRepository;
        _warehouseShippingMethodRepository = warehouseShippingMethodRepository;
        _warehouseRepository = warehouseRepository;
        _shipmentMethodRepository = shipmentMethodRepository;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    public async Task<ShippingLimitsResponseDto> GetLimitsAsync()
    {
        var parcel = await _parcelSystemConfigRepository.GetCurrentAsync();
        var oversized = await _shippingSystemConfigRepository.GetSystemConfigAsync();

        return new ShippingLimitsResponseDto
        {
            ParcelLimits = parcel == null ? null : new ParcelLimitsDto
            {
                MaxParcelWeight = parcel.MaxParcelWeight,
                MaxParcelLength = parcel.MaxParcelLength,
                MaxParcelWidth = parcel.MaxParcelWidth,
                MaxParcelHeight = parcel.MaxParcelHeight,
                MaxParcelDimensionSum = parcel.MaxParcelDimensionSum
            },
            ParcelLimitsUpdatedAt = parcel?.UpdatedAt,
            OversizedLimits = oversized == null ? null : new OversizedLimitsDto
            {
                OversizedMaxWeight = oversized.OversizedMaxWeight,
                OversizedMaxLength = oversized.OversizedMaxLength,
                OversizedMaxWidth = oversized.OversizedMaxWidth,
                OversizedMaxHeight = oversized.OversizedMaxHeight,
                OversizedMaxDimensionSum = oversized.OversizedMaxDimensionSum
            },
            OversizedLimitsUpdatedAt = oversized?.UpdatedAt
        };
    }

    // Append-only: không sửa dòng cũ (đơn/checkout cũ có thể đã dựa trên nó)
    public async Task<ShippingLimitsResponseDto> SetParcelLimitsAsync(
        ParcelLimitsDto dto,
        CancellationToken cancellationToken = default)
    {
        EnsurePositive(
            dto.MaxParcelWeight,
            dto.MaxParcelLength,
            dto.MaxParcelWidth,
            dto.MaxParcelHeight,
            dto.MaxParcelDimensionSum);

        await _parcelSystemConfigRepository.AddAsync(new ParcelSystemConfig
        {
            MaxParcelWeight = dto.MaxParcelWeight,
            MaxParcelLength = dto.MaxParcelLength,
            MaxParcelWidth = dto.MaxParcelWidth,
            MaxParcelHeight = dto.MaxParcelHeight,
            MaxParcelDimensionSum = dto.MaxParcelDimensionSum,
            UpdatedAt = _timeProvider.GetUtcNow().UtcDateTime
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await GetLimitsAsync();
    }

    public async Task<ShippingLimitsResponseDto> SetOversizedLimitsAsync(
        OversizedLimitsDto dto,
        CancellationToken cancellationToken = default)
    {
        EnsurePositive(
            dto.OversizedMaxWeight,
            dto.OversizedMaxLength,
            dto.OversizedMaxWidth,
            dto.OversizedMaxHeight,
            dto.OversizedMaxDimensionSum);

        await _shippingSystemConfigRepository.AddAsync(new ShippingSystemConfig
        {
            OversizedMaxWeight = dto.OversizedMaxWeight,
            OversizedMaxLength = dto.OversizedMaxLength,
            OversizedMaxWidth = dto.OversizedMaxWidth,
            OversizedMaxHeight = dto.OversizedMaxHeight,
            OversizedMaxDimensionSum = dto.OversizedMaxDimensionSum,
            UpdatedAt = _timeProvider.GetUtcNow().UtcDateTime
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return await GetLimitsAsync();
    }

    public async Task<List<WarehouseShippingMethodDto>> GetWarehouseMethodsAsync(int warehouseId)
    {
        _ = await _warehouseRepository.GetByIdAsync(warehouseId)
            ?? throw new NotFoundException("Không tìm thấy warehouse.");

        var links = await _warehouseShippingMethodRepository.GetAllAsync(q => q
            .Include(x => x.ShippingMethod)
            .Where(x => x.WarehouseId == warehouseId));

        return links
            .OrderBy(x => x.ShippingMethodId)
            .Select(ToDto)
            .ToList();
    }

    // Bật/tắt 1 phương thức cho kho (upsert theo warehouse + method)
    public async Task<WarehouseShippingMethodDto> SetWarehouseMethodAsync(
        int warehouseId,
        int shippingMethodId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        _ = await _warehouseRepository.GetByIdAsync(warehouseId)
            ?? throw new NotFoundException("Không tìm thấy warehouse.");

        var method = await _shipmentMethodRepository.GetByIdAsync(shippingMethodId)
            ?? throw new NotFoundException("Không tìm thấy shipping method.");

        var link = (await _warehouseShippingMethodRepository.GetAllAsync(q => q
                .Where(x => x.WarehouseId == warehouseId && x.ShippingMethodId == shippingMethodId)))
            .FirstOrDefault();

        if (link == null)
        {
            link = new WarehouseShippingMethod
            {
                WarehouseId = warehouseId,
                ShippingMethodId = shippingMethodId
            };

            await _warehouseShippingMethodRepository.AddAsync(link);
        }

        else
        {
            // GetAllAsync đọc AsNoTracking → phải đánh dấu Update
            await _warehouseShippingMethodRepository.UpdateAsync(link);
        }

        link.IsActive = isActive;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        link.ShippingMethod = method;
        return ToDto(link);
    }

    private static void EnsurePositive(params decimal[] values)
    {
        if (values.Any(x => x <= 0))
        {
            throw new BadRequestException(
                "Mọi giới hạn cân nặng (gram) và kích thước (cm) phải lớn hơn 0.");
        }
    }

    private static WarehouseShippingMethodDto ToDto(WarehouseShippingMethod x) => new()
    {
        WarehouseId = x.WarehouseId,
        ShippingMethodId = x.ShippingMethodId,
        ShippingMethodName = x.ShippingMethod?.Name ?? string.Empty,
        ShipmentMethodType = x.ShippingMethod?.ShipmentMethodType ?? default,
        IsActive = x.IsActive
    };
}
