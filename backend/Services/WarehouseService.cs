using System.ComponentModel.DataAnnotations;
using AutoMapper;
using es;

public class WarehouseService : IWarehouseService
{
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly IGeocodingService _geocodingService;
    public WarehouseService(
        IWarehouseRepository warehouseRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _warehouseRepository = warehouseRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<List<WarehouseResponseDto>> GetAllAsync()
    {
        var warehouses =
            await _warehouseRepository.GetAllAsync();

        return _mapper.Map<List<WarehouseResponseDto>>(
            warehouses);
    }

    public async Task<WarehouseResponseDto> GetByIdAsync(int id)
    {
        var warehouse =
            await _warehouseRepository.GetByIdAsync(id);

        if (warehouse == null)
            throw new NotFoundException(
                "Không tìm thấy Warehouse.");

        return _mapper.Map<WarehouseResponseDto>(
            warehouse);
    }

  public async Task<WarehouseResponseDto> CreateAsync(
    CreateWarehouseDto dto)
{
    // ============================================================
    // 1. Get country
    // ============================================================

    var country =
        await _countryRepository
            .GetByIdAsync(dto.CountryId);

    if (country == null)
    {
        throw new NotFoundException(
            "Không tìm thấy quốc gia/ vùng lãnh thổ này.");
    }

    // ============================================================
    // 2. Validate address
    // ============================================================

    Province? province = null;
    Ward? ward = null;

    if (country.CountryName == "Vietnam")
    {
        if (!string.IsNullOrWhiteSpace(dto.StateProvince) ||
            !string.IsNullOrWhiteSpace(dto.City))
        {
            throw new ValidationException(
                "StateProvince and City are not used for Vietnam.");
        }

        if (dto.ProvinceId == null)
        {
            throw new ValidationException(
                "Province is required.");
        }

        if (dto.WardId == null)
        {
            throw new ValidationException(
                "Ward is required.");
        }

        // --------------------------------------------------------
        // Check province
        // --------------------------------------------------------

        province =
            await _provinceRepository
                .GetByIdAsync(dto.ProvinceId.Value);

        if (province == null)
        {
            throw new ValidationException(
                "Province does not exist.");
        }

        // --------------------------------------------------------
        // Check ward
        // --------------------------------------------------------

        ward =
            await _wardRepository
                .GetByIdAsync(dto.WardId.Value);

        if (ward == null)
        {
            throw new ValidationException(
                "Ward does not exist.");
        }

        // --------------------------------------------------------
        // Check ward belongs to province
        // --------------------------------------------------------

        if (ward.ProvinceId != dto.ProvinceId)
        {
            throw new ValidationException(
                "Ward does not belong to the selected province.");
        }
    }
    else
    {
        // ========================================================
        // International address
        // ========================================================

        if (dto.ProvinceId != null ||
            dto.WardId != null)
        {
            throw new ValidationException(
                "ProvinceId and WardId are only used for Vietnam.");
        }

        if (string.IsNullOrWhiteSpace(dto.StateProvince))
        {
            throw new ValidationException(
                "State/province cannot be null.");
        }

        if (string.IsNullOrWhiteSpace(dto.City))
        {
            throw new ValidationException(
                "City cannot be null.");
        }

        if (string.IsNullOrWhiteSpace(dto.PostalCode))
        {
            throw new ValidationException(
                "Postal code cannot be null.");
        }
    }

    // ============================================================
    // 3. Get geocoding preview
    // ============================================================

    var preview =
        await _geocodingPreviewStore
            .GetAsync(dto.PreviewToken);

    if (preview == null)
    {
        throw new ValidationException(
            "Geocoding preview không tồn tại hoặc đã hết hạn.");
    }

    // ============================================================
    // 4. Resolve coordinates
    // ============================================================

    double latitude;
    double longitude;

    if (preview.IsReliable)
    {
        // --------------------------------------------------------
        // Mapbox đã xác định vị trí đủ tin cậy.
        // Không tin Latitude/Longitude từ FE.
        // --------------------------------------------------------

        if (preview.Latitude == null ||
            preview.Longitude == null)
        {
            throw new ValidationException(
                "Geocoding preview không có tọa độ hợp lệ.");
        }

        latitude = preview.Latitude.Value;
        longitude = preview.Longitude.Value;
    }
    else
    {
        // --------------------------------------------------------
        // Geocoding không đủ tin cậy.
        // User phải chọn vị trí trên map.
        // --------------------------------------------------------

        if (dto.Latitude == null ||
            dto.Longitude == null)
        {
            throw new ValidationException(
                "Vui lòng chọn vị trí Warehouse trên bản đồ.");
        }

        latitude = dto.Latitude.Value;
        longitude = dto.Longitude.Value;

        if (!CoordinateValidator.IsValid(
                latitude,
                longitude))
        {
            throw new ValidationException(
                "Tọa độ không hợp lệ.");
        }
    }

    // ============================================================
    // 5. Map DTO -> Warehouse
    // ============================================================

    var warehouse =
        _mapper.Map<Warehouse>(dto);

    warehouse.Latitude = latitude;
    warehouse.Longitude = longitude;

    warehouse.GeocodedAt =
        DateTime.UtcNow;

    warehouse.GeocodingProvider =
        preview.Provider;

    warehouse.GeocodingConfidence =
        preview.Confidence;

    warehouse.GeocodingAccuracy =
        preview.Accuracy;

    warehouse.GeocodingSource =
        preview.Source;

    // ============================================================
    // 6. Save
    // ============================================================

    await _warehouseRepository
        .AddAsync(warehouse);

    await _unitOfWork
        .SaveChangesAsync();

    // ============================================================
    // 7. Delete preview
    // ============================================================

    await _geocodingPreviewStore
        .DeleteAsync(dto.PreviewToken);

    // ============================================================
    // 8. Response
    // ============================================================

    return _mapper.Map<WarehouseResponseDto>(
        warehouse);
}

public async Task<WarehouseResponseDto> UpdateAsync(
    int id,
    UpdateWarehouseDto dto)
{
    // ============================================================
    // 1. Get warehouse
    // ============================================================

    var warehouse =
        await _warehouseRepository
            .GetByIdAsync(id);

    if (warehouse == null)
    {
        throw new NotFoundException(
            "Không tìm thấy Warehouse.");
    }

    // ============================================================
    // 2. Get country
    // ============================================================

    var country =
        await _countryRepository
            .GetByIdAsync(dto.CountryId);

    if (country == null)
    {
        throw new NotFoundException(
            "Không tìm thấy quốc gia/ vùng lãnh thổ này.");
    }

    // ============================================================
    // 3. Check whether address has changed
    // ============================================================

    var addressChanged =
        warehouse.AddressDetail != dto.AddressDetail
        || warehouse.StateProvince != dto.StateProvince
        || warehouse.City != dto.City
        || warehouse.PostalCode != dto.PostalCode
        || warehouse.ProvinceId != dto.ProvinceId
        || warehouse.WardId != dto.WardId
        || warehouse.CountryId != dto.CountryId;

    // ============================================================
    // 4. Validate address
    // ============================================================

    Province? province = null;
    Ward? ward = null;

    if (country.CountryName == "Vietnam")
    {
        if (!string.IsNullOrWhiteSpace(dto.StateProvince) ||
            !string.IsNullOrWhiteSpace(dto.City))
        {
            throw new ValidationException(
                "StateProvince and City are not used for Vietnam.");
        }

        if (dto.ProvinceId == null)
        {
            throw new ValidationException(
                "Province is required.");
        }

        if (dto.WardId == null)
        {
            throw new ValidationException(
                "Ward is required.");
        }

        // --------------------------------------------------------
        // Check province
        // --------------------------------------------------------

        province =
            await _provinceRepository
                .GetByIdAsync(dto.ProvinceId.Value);

        if (province == null)
        {
            throw new ValidationException(
                "Province does not exist.");
        }

        // --------------------------------------------------------
        // Check ward
        // --------------------------------------------------------

        ward =
            await _wardRepository
                .GetByIdAsync(dto.WardId.Value);

        if (ward == null)
        {
            throw new ValidationException(
                "Ward does not exist.");
        }

        // --------------------------------------------------------
        // Check ward belongs to province
        // --------------------------------------------------------

        if (ward.ProvinceId != dto.ProvinceId)
        {
            throw new ValidationException(
                "Ward does not belong to the selected province.");
        }
    }
    else
    {
        // ========================================================
        // International address
        // ========================================================

        if (dto.ProvinceId != null ||
            dto.WardId != null)
        {
            throw new ValidationException(
                "ProvinceId and WardId are only used for Vietnam.");
        }

        if (string.IsNullOrWhiteSpace(dto.StateProvince))
        {
            throw new ValidationException(
                "State/province cannot be null.");
        }

        if (string.IsNullOrWhiteSpace(dto.City))
        {
            throw new ValidationException(
                "City cannot be null.");
        }

        if (string.IsNullOrWhiteSpace(dto.PostalCode))
        {
            throw new ValidationException(
                "Postal code cannot be null.");
        }
    }

    // ============================================================
    // 5. Resolve geocoding
    // ============================================================

    if (addressChanged)
    {
        // --------------------------------------------------------
        // Address changed -> Preview is required
        // --------------------------------------------------------

        if (dto.PreviewToken == null)
        {
            throw new ValidationException(
                "Địa chỉ đã thay đổi. Vui lòng thực hiện geocoding preview trước.");
        }

        var preview =
            await _geocodingPreviewStore
                .GetAsync(dto.PreviewToken.Value);

        if (preview == null)
        {
            throw new ValidationException(
                "Geocoding preview không tồn tại hoặc đã hết hạn.");
        }

        double latitude;
        double longitude;

        if (preview.IsReliable)
        {
            // ----------------------------------------------------
            // Reliable -> trust coordinates from Redis
            // ----------------------------------------------------

            if (preview.Latitude == null ||
                preview.Longitude == null)
            {
                throw new ValidationException(
                    "Geocoding preview không có tọa độ hợp lệ.");
            }

            latitude = preview.Latitude.Value;
            longitude = preview.Longitude.Value;
        }
        else
        {
            // ----------------------------------------------------
            // Not reliable -> user must select map location
            // ----------------------------------------------------

            if (dto.Latitude == null ||
                dto.Longitude == null)
            {
                throw new ValidationException(
                    "Vui lòng chọn vị trí Warehouse trên bản đồ.");
            }

            latitude = dto.Latitude.Value;
            longitude = dto.Longitude.Value;

            if (!CoordinateValidator.IsValid(
                    latitude,
                    longitude))
            {
                throw new ValidationException(
                    "Tọa độ không hợp lệ.");
            }
        }

        // --------------------------------------------------------
        // Update coordinates
        // --------------------------------------------------------

        warehouse.Latitude = latitude;
        warehouse.Longitude = longitude;

        warehouse.GeocodedAt =
            DateTime.UtcNow;

        warehouse.GeocodingProvider =
            preview.Provider;

        warehouse.GeocodingConfidence =
            preview.Confidence;

        warehouse.GeocodingAccuracy =
            preview.Accuracy;

        warehouse.GeocodingSource =
            preview.Source;

        // --------------------------------------------------------
        // Delete preview after successful SaveChanges
        // --------------------------------------------------------

        await _unitOfWork
            .SaveChangesAsync();

        await _geocodingPreviewStore
            .DeleteAsync(dto.PreviewToken.Value);
    }
    else
    {
        // --------------------------------------------------------
        // Address did not change.
        // Keep existing geocoding information.
        // --------------------------------------------------------

        warehouse.WarehouseName =
            dto.WarehouseName;

        warehouse.IsActive =
            dto.IsActive;

        return _mapper.Map<WarehouseResponseDto>(
            warehouse);
    }

    // ============================================================
    // 6. Update address fields
    // ============================================================

    warehouse.WarehouseName =
        dto.WarehouseName;

    warehouse.AddressDetail =
        dto.AddressDetail;

    warehouse.StateProvince =
        dto.StateProvince;

    warehouse.City =
        dto.City;

    warehouse.PostalCode =
        dto.PostalCode;

    warehouse.ProvinceId =
        dto.ProvinceId;

    warehouse.WardId =
        dto.WardId;

    warehouse.CountryId =
        dto.CountryId;

    warehouse.IsActive =
        dto.IsActive;

    // ============================================================
    // 7. Save
    // ============================================================

    await _unitOfWork
        .SaveChangesAsync();

    // ============================================================
    // 8. Response
    // ============================================================

    return _mapper.Map<WarehouseResponseDto>(
        warehouse);
}

    public async Task DeleteAsync(int id)
    {
        var warehouse =
            await _warehouseRepository.GetByIdAsync(id);

        if (warehouse == null)
            throw new NotFoundException(
                "Không tìm thấy Warehouse.");

        await _warehouseRepository.DeleteByIdAsync(id);

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task<List<WarehouseChange>> CheckoutReconcile(
    List<WarehouseReconcileInput> inputs)
    {
        var changes = new List<WarehouseChange>();

        if (inputs.Count == 0)
            return changes;

        var warehouseIds = inputs
            .Select(x => x.WarehouseId)
            .Distinct()
            .ToList();

        var warehouses =
            await _warehouseRepository
                .GetAllByIdsAsync(warehouseIds);

        var warehouseDict = warehouses
            .ToDictionary(x => x.Id);

        foreach (var input in inputs)
        {
            if (!warehouseDict.TryGetValue(
                    input.WarehouseId,
                    out var warehouse))
            {
                changes.Add(new WarehouseChange
                {
                    Type = WarehouseChangeType.NotFound,
                    WarehouseId = input.WarehouseId
                });

                continue;
            }

            if (!warehouse.IsActive)
            {
                changes.Add(new WarehouseChange
                {
                    Type = WarehouseChangeType.Inactive,
                    WarehouseId = warehouse.Id
                });
            }
        }

        return changes;
    }
}