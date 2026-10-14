using System.Text.Json;
using System.ComponentModel.DataAnnotations;
using Application.Addresses.DTOs;
using Application.Common.Geocoding;
using Infrastructure.Geocoding.Preview;
using AutoMapper;
using es;

public class UserAddressService : IUserAddressService
{
    private readonly IUserAddressRepository _userAddressRepository;
    private readonly IWardRepository _wardRepository;
    private readonly IProvinceRepository _provinceRepository;
    private readonly IBaseRepository<Countries> _countryRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly IGeocodingPreviewStore _geocodingPreviewStore;

    public UserAddressService(IWardRepository wardRepository,
    IUserRepository userRepository,
IProvinceRepository provinceRepository,
IBaseRepository<Countries> countryRepository, IUserAddressRepository userAddressRepository, ICurrentUserService currentUserService, IUnitOfWork unitOfWork, IMapper mapper,
    IGeocodingPreviewStore geocodingPreviewStore)
    {
        _geocodingPreviewStore = geocodingPreviewStore;
        _userAddressRepository = userAddressRepository;
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _wardRepository = wardRepository;
        _countryRepository = countryRepository;
        _provinceRepository = provinceRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<List<UserAddress>?> PrepareUserAddressData()
    {

        var userId = _currentUserService.UserId;
        var userAddresses = await _userAddressRepository.GetUserAddressesByUserIdAsync(userId);
        if (userAddresses == null || !userAddresses.Any()) return [];
        return userAddresses;

    }

    public async Task<List<UserAddressResponseDto>> GetUserAddressesByUserIdAsync(int userId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null) throw new NotFoundException("Không tìm thấy thông tin người dùng này.");
        var addresses = await _userAddressRepository.GetUserAddressesByUserIdAsync(userId);
        if (!addresses.Any()) throw new NotFoundException("Không tìm thấy bất kỳ thông tin địa chỉ nào của user.");
        return _mapper.Map<List<UserAddressResponseDto>>(addresses);
    }

    public async Task<List<UserAddressResponseDto>> GetMyAddresses()
    {
        var userId = _currentUserService.UserId;
        var addresses = await _userAddressRepository.GetUserAddressesByUserIdAsync(userId);

        return _mapper.Map<List<UserAddressResponseDto>>(addresses);

    }

public async Task<UserAddressResponseDto> CreateAsync(
    CreateUserAddressDto dto,
    CancellationToken cancellationToken = default)
{
    // ============================================================
    // 1. Get country
    // ============================================================

    var country =
        await _countryRepository.GetByIdAsync(dto.CountryId);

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
        // Vietnam không dùng StateProvince / City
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

        // Check province
        province =
            await _provinceRepository.GetByIdAsync(dto.ProvinceId.Value);

        if (province == null)
        {
            throw new ValidationException(
                "Province does not exist.");
        }

        // Check ward
        ward =
            await _wardRepository.GetByIdAsync(dto.WardId.Value);

        if (ward == null)
        {
            throw new ValidationException(
                "Ward does not exist.");
        }

        // Check ward belongs to province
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
                "ProvinceID and WardID are only used for Vietnam.");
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
    // 3. Get current user
    // ============================================================

    var userId =
        _currentUserService.UserId;

    // ============================================================
    // 4. Get geocoding preview
    // ============================================================

    var preview =
        await _geocodingPreviewStore.GetAsync(
            dto.PreviewToken ?? throw new ValidationException(
                "Vui lòng thực hiện geocoding preview trước."),
            cancellationToken);

    if (preview == null)
    {
        throw new ValidationException(
            "Geocoding preview không tồn tại hoặc đã hết hạn.");
    }

    // ============================================================
    // 5. Resolve coordinates
    // ============================================================

    double latitude;
    double longitude;

    if (preview.IsReliable)
    {
        // --------------------------------------------------------
        // Reliable:
        // dùng tọa độ đã được Mapbox xác nhận trong preview.
        // Không tin coordinates từ FE.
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
        // Not reliable:
        // FE đã cho user chọn vị trí trên map.
        // --------------------------------------------------------

        if (dto.Latitude == null ||
            dto.Longitude == null)
        {
            throw new ValidationException(
                "Vui lòng chọn vị trí địa chỉ trên bản đồ.");
        }

        latitude = dto.Latitude.Value;
        longitude = dto.Longitude.Value;

        CoordinateValidator.Validate(
                latitude,
                longitude);
    }

    // ============================================================
    // 6. Handle default address
    // ============================================================

    if (dto.IsDefault)
    {
        var defaultAddress =
            await _userAddressRepository
                .GetCurrentDefaultAddressAsync(
                    _currentUserService.UserId,
                    cancellationToken);

        if (defaultAddress != null)
        {
            defaultAddress.IsDefault = false;
        }
    }

    // ============================================================
    // 7. Map DTO -> UserAddress
    // ============================================================

    var userAddress =
        _mapper.Map<UserAddress>(dto);

    userAddress.UserId =
        userId;

    // Entity lưu tên tỉnh/phường (snapshot) thay vì Id
    userAddress.ProvinceName =
        province?.FullName!;

    userAddress.WardName =
        ward?.FullName!;

    userAddress.GeocodingProvider =
        preview.Provider;

    userAddress.GeocodingConfidence =
        preview.Confidence;

    userAddress.GeocodingAccuracy =
        preview.Accuracy;

    userAddress.GeocodingSource =
        GeocodingPreviewConfirmation.ResolveSource(
            preview,
            latitude,
            longitude);

    userAddress.Latitude =
        latitude;

    userAddress.Longitude =
        longitude;

    userAddress.GeocodedAt =
        preview.CreatedAtUtc;

    // ============================================================
    // 8. Save
    // ============================================================

    await _userAddressRepository
        .AddAsync(userAddress);

    await _unitOfWork
        .SaveChangesAsync(cancellationToken);

    // ============================================================
    // 9. Delete preview
    // ============================================================

    await _geocodingPreviewStore.DeleteAsync(
        dto.PreviewToken!.Value,
        cancellationToken);

    // ============================================================
    // 10. Response
    // ============================================================

    return _mapper.Map<UserAddressResponseDto>(
        userAddress);
}

    public async Task ToggleUserAddressDefaultAsync(int addressId)
    {
        int userId = _currentUserService.UserId;
        var address = await _userAddressRepository.GetByIdAndUserIdAsync(addressId, userId);
        if (address == null) throw new NotFoundException("Không tìm thấy thông tin địa chỉ này.");
        if (address.IsDefault) return;
        var defaultAddress = await _userAddressRepository.GetCurrentDefaultAddressAsync(userId);
        if (defaultAddress != null)
        {
            defaultAddress.IsDefault = false;
        }
        address.IsDefault = true;
        await _unitOfWork.SaveChangesAsync();
    }

  public async Task<bool> UpdateAsync(
    int addressId,
    UpdateUserAddressDto dto,
    CancellationToken cancellationToken = default)
{
    // ============================================================
    // 1. Get address
    // ============================================================

    var address =
        await _userAddressRepository
            .GetByIdAsync(addressId);

    if (address == null)
    {
        throw new NotFoundException(
            "Không tìm thấy thông tin địa chỉ này.");
    }

    // ============================================================
    // 2. Get current user
    // ============================================================

    var userId =
        _currentUserService.UserId;

    // Make sure this address belongs to current user
    if (address.UserId != userId)
    {
        throw new NotFoundException(
            "Không tìm thấy thông tin địa chỉ này.");
    }

    // ============================================================
    // 3. Country cannot be changed
    // ============================================================

    if (dto.CountryId != address.CountryId)
    {
        throw new BadRequestException(
            "Thông tin quốc gia không thể bị chỉnh sửa, " +
            "vui lòng tạo thông tin địa chỉ mới nếu muốn đổi quốc gia.");
    }

    var country =
        await _countryRepository
            .GetByIdAsync(dto.CountryId);

    if (country == null)
    {
        throw new NotFoundException(
            "Không tìm thấy quốc gia/ vùng lãnh thổ này.");
    }

    // ============================================================
    // 4. Validate address
    // ============================================================

    Province? province = null;
    Ward? ward = null;

    if (country.CountryName == "Vietnam")
    {
        // --------------------------------------------------------
        // Vietnam
        // --------------------------------------------------------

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

        // Check province
        province =
            await _provinceRepository
                .GetByIdAsync(dto.ProvinceId.Value);

        if (province == null)
        {
            throw new ValidationException(
                "Province does not exist.");
        }

        // Check ward
        ward =
            await _wardRepository
                .GetByIdAsync(dto.WardId.Value);

        if (ward == null)
        {
            throw new ValidationException(
                "Ward does not exist.");
        }

        // Check ward belongs to province
        if (ward.ProvinceId != dto.ProvinceId)
        {
            throw new ValidationException(
                "Ward does not belong to the selected province.");
        }
    }
    else
    {
        // --------------------------------------------------------
        // International address
        // --------------------------------------------------------

        if (dto.ProvinceId != null ||
            dto.WardId != null)
        {
            throw new ValidationException(
                "ProvinceID and WardID are only used for Vietnam.");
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
    // 5. Get geocoding preview
    // ============================================================

    var preview =
        await _geocodingPreviewStore
            .GetAsync(
                dto.PreviewToken ?? throw new ValidationException(
                "Vui lòng thực hiện geocoding preview trước."),
                cancellationToken);

    if (preview == null)
    {
        throw new ValidationException(
            "Geocoding preview không tồn tại hoặc đã hết hạn.");
    }

    // ============================================================
    // 6. Resolve coordinates
    // ============================================================

    double latitude;
    double longitude;

    if (preview.IsReliable)
    {
        // --------------------------------------------------------
        // Reliable:
        // Use coordinates from Redis.
        // Do NOT trust coordinates sent from FE.
        // --------------------------------------------------------

        if (preview.Latitude == null ||
            preview.Longitude == null)
        {
            throw new ValidationException(
                "Geocoding preview không có tọa độ hợp lệ.");
        }

        latitude =
            preview.Latitude.Value;

        longitude =
            preview.Longitude.Value;
    }
    else
    {
        // --------------------------------------------------------
        // Not reliable:
        // User selected location on FE map.
        // --------------------------------------------------------

        if (dto.Latitude == null ||
            dto.Longitude == null)
        {
            throw new ValidationException(
                "Vui lòng chọn vị trí trên bản đồ.");
        }

        latitude =
            dto.Latitude.Value;

        longitude =
            dto.Longitude.Value;

     CoordinateValidator.Validate(
                latitude,
                longitude);
    }

    // ============================================================
    // 7. Handle default address
    // ============================================================

    if (dto.IsDefault && !address.IsDefault)
    {
        var defaultAddress =
            await _userAddressRepository
                .GetCurrentDefaultAddressAsync(
                    _currentUserService.UserId,
                    cancellationToken);

        if (defaultAddress != null)
        {
            defaultAddress.IsDefault = false;
        }
    }

    // User cannot remove default if this is the only address
    if (!dto.IsDefault && address.IsDefault)
    {
        var addresses =
            await _userAddressRepository
                .GetUserAddressesByUserIdAsync(userId);

        if (addresses.Count <= 1)
        {
            throw new BadRequestException(
                "Danh sách thông tin nhận hàng phải luôn có " +
                "ít nhất một thông tin đặt làm mặc định.");
        }

        var anotherAddress =
            addresses.FirstOrDefault(
                x => x.Id != addressId);

        if (anotherAddress != null)
        {
            anotherAddress.IsDefault = true;
        }
    }

    // ============================================================
    // 8. Update entity
    // ============================================================

    address.ReceiverName =
        dto.ReceiverName;

    address.ReceiverPhone =
        dto.ReceiverPhone;

    address.StateProvince =
        dto.StateProvince;

    address.CountryId =
        dto.CountryId;

    address.ProvinceName =
        province?.FullName!;

    address.WardName =
        ward?.FullName!;

    address.PostalCode =
        dto.PostalCode;

    address.City =
        dto.City;

    address.AddressDetail =
        dto.AddressDetail;

    address.IsDefault =
        dto.IsDefault;

    address.Latitude =
        latitude;

    address.Longitude =
        longitude;

    address.GeocodedAt =
        DateTime.UtcNow;

    // ============================================================
    // 9. Save
    // ============================================================

    await _unitOfWork
        .SaveChangesAsync(cancellationToken);

    // ============================================================
    // 10. Delete preview
    // ============================================================

    await _geocodingPreviewStore
        .DeleteAsync(
            dto.PreviewToken!.Value,
            cancellationToken);

    return true;
}

    public async Task DeleteUserAddressByIdAsync(int addressId)
    {
        var userId = _currentUserService.UserId;
        var address = await _userAddressRepository.GetByIdAndUserIdAsync(addressId, userId);
        if (address == null) throw new NotFoundException("không tìm thấy thông tin địa chỉ này.");

        // Xóa địa chỉ default → chuyển default sang địa chỉ còn lại đầu tiên
        if (address.IsDefault)
        {
            var nextDefault = (await _userAddressRepository.GetUserAddressesByUserIdAsync(userId))
                .FirstOrDefault(x => x.Id != addressId);
            if (nextDefault != null) nextDefault.IsDefault = true;
        }

        _userAddressRepository.Delete(address);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task<UserAddress> ValidateUserAddressAsync(
        int userAddressId,
        int userId)
    {
        var address =
            await _userAddressRepository.GetByIdAndUserIdAsync(
                userAddressId,
                userId);

        if (address == null)
            throw new NotFoundException("Không tìm thấy địa chỉ giao hàng của bạn.");

        return address;
    }


   public async Task<List<UserAddressChange>>
    CheckoutReconcile(
        List<UserAddressReconcileInput> inputs)
{
    if (inputs.Count == 0)
    {
        return [];
    }

    var addressIds =
        inputs
            .Select(x => x.UserAddressId)
            .Distinct()
            .ToList();

    var addresses =
        await _userAddressRepository
            .GetForCheckoutReconcileAsync(
                addressIds);

    var addressDictionary =
        addresses.ToDictionary(x => x.Id);

    var changes =
        new List<UserAddressChange>();

    foreach (var input in inputs)
    {
        if (!addressDictionary.TryGetValue(
                input.UserAddressId,
                out var currentAddress))
        {
            changes.Add(new UserAddressChange
            {
                Type =
                    UserAddressChangeType.NotFound,

                UserAddressId =
                    input.UserAddressId,

                OldValue =
                    JsonSerializer.Serialize(input),

                Message =
                    "User address no longer exists."
            });

            continue;
        }

        if (!IsSameAddress(
                input,
                currentAddress))
        {
            changes.Add(new UserAddressChange
            {
                Type =
                    UserAddressChangeType.AddressChanged,

                UserAddressId =
                    input.UserAddressId,

                OldValue =
                    JsonSerializer.Serialize(input),

                NewValue =
                    JsonSerializer.Serialize(
                        currentAddress),

                Message =
                    "User address has changed."
            });
        }
    }

    return changes;
}

private static bool IsSameAddress(
    UserAddressReconcileInput input,
    UserAddress current)
{
    return
        input.AddressDetail ==
            current.AddressDetail &&

        input.StateProvince ==
            current.StateProvince &&

        input.City ==
            current.City &&

        input.PostalCode ==
            current.PostalCode &&

        input.ProvinceName ==
            current.ProvinceName &&

        input.WardName ==
            current.WardName &&

        input.CountryId ==
            current.CountryId &&

        input.Latitude ==
            current.Latitude &&

        input.Longitude ==
            current.Longitude;
}
}
