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

    // Provider (tích hợp) mỗi kho được dùng + mã shop của kho ở provider (policy 12)
    Task<List<WarehouseShippingProviderDto>> GetWarehouseProvidersAsync(int warehouseId);

    Task<WarehouseShippingProviderDto> SetWarehouseProviderAsync(
        int warehouseId,
        string providerCode,
        SetWarehouseShippingProviderDto dto,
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
    private readonly IBaseRepository<WarehouseShippingProvider> _warehouseProviderRepository;
    private readonly IBaseRepository<ShipmentProvider> _shipmentProviderRepository;
    private readonly IEnumerable<IShippingProvider> _providerAdapters;
    private readonly ICurrentUserService _currentUserService;

    public ShippingConfigService(
        IParcelSystemConfigRepository parcelSystemConfigRepository,
        IShippingSystemConfigRepository shippingSystemConfigRepository,
        IWarehouseShippingMethodRepository warehouseShippingMethodRepository,
        IWarehouseRepository warehouseRepository,
        IShipmentMethodRepository shipmentMethodRepository,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        IBaseRepository<WarehouseShippingProvider> warehouseProviderRepository,
        IBaseRepository<ShipmentProvider> shipmentProviderRepository,
        IEnumerable<IShippingProvider> providerAdapters,
        ICurrentUserService currentUserService)
    {
        _warehouseProviderRepository = warehouseProviderRepository;
        _shipmentProviderRepository = shipmentProviderRepository;
        _providerAdapters = providerAdapters;
        _currentUserService = currentUserService;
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

        // Mọi phương thức đang dùng được của shop; kho chưa cấu hình → hiện "tắt" để Admin bật được ngay
        // (SetWarehouseMethodAsync tạo dòng khi chưa có). Trước: kho mới / kho cửa hàng không có dòng → màn hình trống.
        // "Nhận tại cửa hàng" không phải cách giao của kho (cấu hình ở module cửa hàng) → không liệt kê, không bật ở đây
        var methods = await _shipmentMethodRepository.GetAllAsync(q => q.Where(x => x.IsActive && x.ShipmentMethodType != ShippingMethodType.StorePickup));
        var unconfigured = methods
            .Where(m => links.All(l => l.ShippingMethodId != m.Id))
            .Select(m => ToDto(new WarehouseShippingMethod { WarehouseId = warehouseId, ShippingMethodId = m.Id, ShippingMethod = m, IsActive = false }, configured: false));

        return links
            .Select(ToDto)
            .Concat(unconfigured)
            .OrderBy(x => x.ShippingMethodId)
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
        // Bật dòng này sẽ làm kho bị coi là giao tận nơi được (WarehouseFulfilmentRules.CanShipOnlineOrders)
        if (method.ShipmentMethodType == ShippingMethodType.StorePickup)
            throw new BadRequestException("Nhận tại cửa hàng được bật ở cấu hình cửa hàng, không bật theo kho ở đây.");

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

    public async Task<List<WarehouseShippingProviderDto>> GetWarehouseProvidersAsync(int warehouseId)
    {
        _ = await _warehouseRepository.GetByIdAsync(warehouseId)
            ?? throw new NotFoundException("Không tìm thấy warehouse.");

        var catalog = await _shipmentProviderRepository.GetAllAsync(q => q.OrderBy(x => x.Id));
        var links = await _warehouseProviderRepository.GetAllAsync(q => q.Where(x => x.WarehouseId == warehouseId));

        // Liệt kê cả provider trong danh mục chưa bật cho kho, kèm trạng thái tích hợp thực tế
        return catalog
            .Select(provider => ToProviderDto(
                warehouseId,
                provider,
                links.FirstOrDefault(x => x.ShipmentProviderId == provider.Id)))
            .ToList();
    }

    // Bật/tắt provider cho 1 kho. Chỉ bật được provider active, có adapter và đủ credentials;
    // không đụng tới kho khác (mỗi dòng theo warehouse + provider).
    public async Task<WarehouseShippingProviderDto> SetWarehouseProviderAsync(
        int warehouseId,
        string providerCode,
        SetWarehouseShippingProviderDto dto,
        CancellationToken cancellationToken = default)
    {
        _ = await _warehouseRepository.GetByIdAsync(warehouseId)
            ?? throw new NotFoundException("Không tìm thấy warehouse.");

        var provider = (await _shipmentProviderRepository.GetAllAsync(q => q
                .Where(x => x.ShipmentProviderCode == providerCode)))
            .FirstOrDefault()
            ?? throw new NotFoundException($"Không có nhà vận chuyển '{providerCode}' trong danh mục.");

        var shopId = string.IsNullOrWhiteSpace(dto.ExternalShopId) ? null : dto.ExternalShopId.Trim();

        if (shopId is { Length: > 50 })
            throw new BadRequestException("Mã shop của nhà vận chuyển tối đa 50 ký tự.");

        if (dto.IsEnabled)
        {
            if (!provider.IsActive)
                throw new BadRequestException($"Nhà vận chuyển '{providerCode}' đang bị tắt trong danh mục.");

            var adapter = FindAdapter(provider.ShipmentProviderCode)
                ?? throw new BadRequestException($"Nhà vận chuyển '{providerCode}' chưa được tích hợp (không có adapter).");

            if (!adapter.IsConfigured)
                throw new BadRequestException($"Nhà vận chuyển '{providerCode}' chưa có cấu hình credentials.");
        }

        var link = (await _warehouseProviderRepository.GetAllAsync(q => q
                .Where(x => x.WarehouseId == warehouseId && x.ShipmentProviderId == provider.Id)))
            .FirstOrDefault();

        if (link == null)
        {
            link = new WarehouseShippingProvider
            {
                WarehouseId = warehouseId,
                ShipmentProviderId = provider.Id
            };

            await _warehouseProviderRepository.AddAsync(link);
        }
        else
        {
            await _warehouseProviderRepository.UpdateAsync(link);
        }

        link.IsEnabled = dto.IsEnabled;
        link.ExternalShopId = shopId;
        link.UpdatedAt = _timeProvider.GetUtcNow().UtcDateTime;
        link.UpdatedByUserId = CurrentUserIdOrNull();

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToProviderDto(warehouseId, provider, link);
    }

    // API admin luôn có user; seed Development lúc khởi động không có HttpContext → null = hệ thống
    private int? CurrentUserIdOrNull()
    {
        try
        {
            return _currentUserService.UserId;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private IShippingProvider? FindAdapter(string code) =>
        _providerAdapters.FirstOrDefault(x => string.Equals(x.ShippingCode, code, StringComparison.OrdinalIgnoreCase));

    private WarehouseShippingProviderDto ToProviderDto(
        int warehouseId,
        ShipmentProvider provider,
        WarehouseShippingProvider? link)
    {
        var adapter = FindAdapter(provider.ShipmentProviderCode);

        return new WarehouseShippingProviderDto
        {
            WarehouseId = warehouseId,
            ProviderCode = provider.ShipmentProviderCode,
            ProviderName = provider.ShipmentProviderName,
            IsProviderActive = provider.IsActive,
            HasAdapter = adapter != null,
            IsConfigured = adapter?.IsConfigured ?? false,
            IsEnabled = link?.IsEnabled ?? false,
            ExternalShopId = link?.ExternalShopId,
            UpdatedAt = link?.UpdatedAt
        };
    }

    private static void EnsurePositive(params decimal[] values)
    {
        if (values.Any(x => x <= 0))
        {
            throw new BadRequestException(
                "Mọi giới hạn cân nặng (gram) và kích thước (cm) phải lớn hơn 0.");
        }
    }

    private static WarehouseShippingMethodDto ToDto(WarehouseShippingMethod x) => ToDto(x, configured: true);

    private static WarehouseShippingMethodDto ToDto(WarehouseShippingMethod x, bool configured) => new()
    {
        HasWarehouseSetting = configured,
        WarehouseId = x.WarehouseId,
        ShippingMethodId = x.ShippingMethodId,
        ShippingMethodName = x.ShippingMethod?.Name ?? string.Empty,
        ShipmentMethodType = x.ShippingMethod?.ShipmentMethodType ?? default,
        IsActive = x.IsActive
    };
}
