using System.Text.Json;
using Application.Common.Geocoding;
using Infrastructure.Geocoding.Preview;
using AutoMapper;
using es;

public class WarehouseService : IWarehouseService
{
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly IAddressInputService _addressInput;

    public WarehouseService(
        IWarehouseRepository warehouseRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper,
        IAddressInputService addressInput)
    {
        _addressInput = addressInput;
        _warehouseRepository = warehouseRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<List<WarehouseResponseDto>> GetAllAsync()
    {
        var warehouses =
            await _warehouseRepository.GetAllWithLocationAsync();

        return _mapper.Map<List<WarehouseResponseDto>>(
            warehouses);
    }

    public async Task<WarehouseResponseDto> GetByIdAsync(int id)
    {
        var warehouse =
            await _warehouseRepository.GetWithLocationAsync(id);

        if (warehouse == null)
            throw new NotFoundException(
                "Không tìm thấy Warehouse.");

        return _mapper.Map<WarehouseResponseDto>(
            warehouse);
    }

  public async Task<WarehouseResponseDto> CreateAsync(
    CreateWarehouseDto dto)
{
    // Kiểm địa chỉ + xác nhận tọa độ: một nơi chung với địa chỉ khách (AddressInputService)
    await _addressInput.ValidateAsync(
        new AddressInput(dto.CountryId, dto.ProvinceId, dto.WardId, dto.StateProvince, dto.City, dto.PostalCode));
    var location = await _addressInput.ConfirmLocationAsync(dto.PreviewToken, dto.Latitude, dto.Longitude);

    var warehouse = _mapper.Map<Warehouse>(dto);
    warehouse.AcceptsOnlineOrders = dto.AcceptsOnlineOrders ?? true;
    ApplyLocation(warehouse, location);

    await _warehouseRepository.AddAsync(warehouse);
    await _unitOfWork.SaveChangesAsync();
    await _addressInput.ConsumePreviewAsync(dto.PreviewToken);

    return await GetByIdAsync(warehouse.Id);
}

private static void ApplyLocation(Warehouse warehouse, ConfirmedLocation location)
{
    warehouse.Latitude = location.Latitude;
    warehouse.Longitude = location.Longitude;
    warehouse.GeocodedAt = location.Preview.CreatedAtUtc;
    warehouse.GeocodingProvider = location.Preview.Provider;
    warehouse.GeocodingConfidence = location.Preview.Confidence;
    warehouse.GeocodingAccuracy = location.Preview.Accuracy;
    warehouse.GeocodingSource = location.Source;
}

public async Task<WarehouseResponseDto> UpdateAsync(
    int id,
    UpdateWarehouseDto dto)
{
    var warehouse = await _warehouseRepository.GetByIdAsync(id)
        ?? throw new NotFoundException("Không tìm thấy Warehouse.");

    await _addressInput.ValidateAsync(
        new AddressInput(dto.CountryId, dto.ProvinceId, dto.WardId, dto.StateProvince, dto.City, dto.PostalCode));

    var addressChanged =
        warehouse.AddressDetail != dto.AddressDetail
        || warehouse.StateProvince != dto.StateProvince
        || warehouse.City != dto.City
        || warehouse.PostalCode != dto.PostalCode
        || warehouse.ProvinceId != dto.ProvinceId
        || warehouse.WardId != dto.WardId
        || warehouse.CountryId != dto.CountryId;

    // Tọa độ quyết định hỏa tốc (khoảng cách kho → khách). Geocode lại khi: đổi địa chỉ, kho chưa có tọa độ
    // (quy tắc user 2026-10-22: kho phải có tọa độ, kể cả kho cũ / seed), hoặc admin gửi preview mới để chỉnh vị trí.
    var hasCoordinates = warehouse.Latitude != null && warehouse.Longitude != null;
    var relocate = RelocationRules.MustRelocate(addressChanged, hasCoordinates, dto.PreviewToken != null);

    if (relocate)
    {
        if (dto.PreviewToken == null)
            throw new BadRequestException(RelocationRules.MissingPreviewMessage(addressChanged, "Kho"));

        var location = await _addressInput.ConfirmLocationAsync(dto.PreviewToken, dto.Latitude, dto.Longitude);
        ApplyLocation(warehouse, location);

        warehouse.AddressDetail = dto.AddressDetail;
        warehouse.StateProvince = dto.StateProvince;
        warehouse.City = dto.City;
        warehouse.PostalCode = dto.PostalCode;
        warehouse.ProvinceId = dto.ProvinceId;
        warehouse.WardId = dto.WardId;
        warehouse.CountryId = dto.CountryId;
    }

    // Trước s14: địa chỉ không đổi thì đổi tên / IsActive rồi return mà KHÔNG lưu, và ContactPhone không bao giờ
    // được ghi (GHN cần SĐT kho cho đơn trả hàng).
    warehouse.WarehouseName = dto.WarehouseName;
    warehouse.IsActive = dto.IsActive;
    // null = giữ nguyên (client cũ không gửi trường này không vô tình tắt nhận đơn online)
    if (dto.AcceptsOnlineOrders is { } acceptsOnline)
        warehouse.AcceptsOnlineOrders = acceptsOnline;
    warehouse.ContactPhone = string.IsNullOrWhiteSpace(dto.ContactPhone) ? null : dto.ContactPhone.Trim();

    // Lưu một lần, rồi mới xóa preview đã dùng
    await _unitOfWork.SaveChangesAsync();
    if (relocate)
        await _addressInput.ConsumePreviewAsync(dto.PreviewToken!.Value);

    return await GetByIdAsync(warehouse.Id);
}

    public async Task DeleteAsync(int id)
    {
        var warehouse =
            await _warehouseRepository.GetByIdAsync(id);

        if (warehouse == null)
            throw new NotFoundException(
                "Không tìm thấy Warehouse.");

        await _warehouseRepository.DeleteByIdAsync(id);

        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Kho đang có tồn kho, đơn hàng hoặc cấu hình liên quan, không thể xóa. Hãy ngừng hoạt động kho (IsActive = false) thay vì xóa.");
    }
}