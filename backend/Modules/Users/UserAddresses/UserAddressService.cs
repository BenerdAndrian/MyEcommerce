using System.Text.Json;
using Application.Addresses.DTOs;
using Application.Common.Geocoding;
using Infrastructure.Geocoding.Preview;
using AutoMapper;
using es;

public class UserAddressService : IUserAddressService
{
    private readonly IUserAddressRepository _userAddressRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly IAddressInputService _addressInput;

    private readonly CounterCheckoutContext _counter;

    public UserAddressService(
        IUserRepository userRepository,
        IUserAddressRepository userAddressRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        IMapper mapper,
        IAddressInputService addressInput,
        CounterCheckoutContext counter)
    {
        _counter = counter;
        _addressInput = addressInput;
        _userAddressRepository = userAddressRepository;
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<List<UserAddressResponseDto>> GetUserAddressesByUserIdAsync(int userId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null) throw new NotFoundException("Không tìm thấy thông tin người dùng này.");
        var addresses = await _userAddressRepository.GetUserAddressesByUserIdAsync(userId);
        // User chưa có địa chỉ: danh sách rỗng (không phải lỗi)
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
    // Kiểm địa chỉ + xác nhận tọa độ: một nơi chung với kho (AddressInputService)
    var validated = await _addressInput.ValidateAsync(
        new AddressInput(dto.CountryId, dto.ProvinceId, dto.WardId, dto.StateProvince, dto.City, dto.PostalCode),
        cancellationToken);
    var location = await _addressInput.ConfirmLocationAsync(dto.PreviewToken, dto.Latitude, dto.Longitude, cancellationToken);

    // s15v O3-2: quầy nhập hộ địa chỉ cho khách (CounterCheckoutContext); còn lại là địa chỉ của chính người đăng nhập
    var userId = _counter.CustomerOr(_currentUserService.UserId);

    // Luôn có đúng một địa chỉ mặc định: địa chỉ đầu tiên là mặc định dù client không chọn (s15i)
    var defaultAddress = await _userAddressRepository.GetCurrentDefaultAddressAsync(userId, cancellationToken);
    var makeDefault = dto.IsDefault || defaultAddress == null;
    if (dto.IsDefault && defaultAddress != null)
        defaultAddress.IsDefault = false;

    var userAddress = _mapper.Map<UserAddress>(dto);
    userAddress.UserId = userId;
    userAddress.IsDefault = makeDefault;
    // Entity lưu tên tỉnh/phường (snapshot) thay vì Id
    userAddress.ProvinceName = validated.Province?.FullName!;
    userAddress.WardName = validated.Ward?.FullName!;
    userAddress.ProvinceId = validated.Province?.Id;
    userAddress.WardId = validated.Ward?.Id;
    ApplyLocation(userAddress, location);

    await _userAddressRepository.AddAsync(userAddress);
    await _unitOfWork.SaveChangesAsync(cancellationToken);
    await _addressInput.ConsumePreviewAsync(dto.PreviewToken!.Value, cancellationToken);

    return _mapper.Map<UserAddressResponseDto>(userAddress);
}

// Tọa độ + nguồn geocode lưu cùng địa chỉ (s15c: sửa địa chỉ trước đây giữ provider/độ tin cậy/nguồn cũ)
private static void ApplyLocation(UserAddress address, ConfirmedLocation location)
{
    address.Latitude = location.Latitude;
    address.Longitude = location.Longitude;
    address.GeocodedAt = location.Preview.CreatedAtUtc;
    address.GeocodingProvider = location.Preview.Provider;
    address.GeocodingConfidence = location.Preview.Confidence;
    address.GeocodingAccuracy = location.Preview.Accuracy;
    address.GeocodingSource = location.Source;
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
    var userId = _currentUserService.UserId;

    // Địa chỉ của người khác trả cùng 404 như không tồn tại
    var address = await _userAddressRepository.GetByIdAsync(addressId);
    if (address == null || address.UserId != userId)
        throw new NotFoundException("Không tìm thấy thông tin địa chỉ này.");

    if (dto.CountryId != address.CountryId)
    {
        throw new BadRequestException(
            "Thông tin quốc gia không thể bị chỉnh sửa, " +
            "vui lòng tạo thông tin địa chỉ mới nếu muốn đổi quốc gia.");
    }

    var validated = await _addressInput.ValidateAsync(
        new AddressInput(dto.CountryId, dto.ProvinceId, dto.WardId, dto.StateProvince, dto.City, dto.PostalCode),
        cancellationToken);
    var provinceName = validated.Province?.FullName;
    var wardName = validated.Ward?.FullName;

    // Chỉ đổi người nhận / SĐT / mặc định thì giữ tọa độ (trước s15i luôn bắt preview) — RelocationRules
    var addressChanged =
        address.AddressDetail != dto.AddressDetail
        || address.StateProvince != dto.StateProvince
        || address.City != dto.City
        || address.PostalCode != dto.PostalCode
        || address.ProvinceName != provinceName
        || address.WardName != wardName;
    var hasCoordinates = address.Latitude != null && address.Longitude != null;
    var relocate = RelocationRules.MustRelocate(addressChanged, hasCoordinates, dto.PreviewToken != null);
    if (relocate && dto.PreviewToken == null)
        throw new BadRequestException(RelocationRules.MissingPreviewMessage(addressChanged, "Địa chỉ"));
    var location = relocate
        ? await _addressInput.ConfirmLocationAsync(dto.PreviewToken, dto.Latitude, dto.Longitude, cancellationToken)
        : null;

    // Luôn có đúng một địa chỉ mặc định
    if (dto.IsDefault && !address.IsDefault)
    {
        var defaultAddress = await _userAddressRepository.GetCurrentDefaultAddressAsync(userId, cancellationToken);
        if (defaultAddress != null)
            defaultAddress.IsDefault = false;
    }

    if (!dto.IsDefault && address.IsDefault)
    {
        var addresses = await _userAddressRepository.GetUserAddressesByUserIdAsync(userId);
        if (addresses.Count <= 1)
        {
            throw new BadRequestException(
                "Danh sách thông tin nhận hàng phải luôn có " +
                "ít nhất một thông tin đặt làm mặc định.");
        }

        var anotherAddress = addresses.FirstOrDefault(x => x.Id != addressId);
        if (anotherAddress != null)
            anotherAddress.IsDefault = true;
    }

    address.ReceiverName = dto.ReceiverName;
    address.ReceiverPhone = dto.ReceiverPhone;
    address.StateProvince = dto.StateProvince;
    address.CountryId = dto.CountryId;
    address.ProvinceName = provinceName!;
    address.WardName = wardName!;
    address.ProvinceId = validated.Province?.Id;
    address.WardId = validated.Ward?.Id;
    address.PostalCode = dto.PostalCode;
    address.City = dto.City;
    address.AddressDetail = dto.AddressDetail;
    address.IsDefault = dto.IsDefault;
    if (location != null)
        ApplyLocation(address, location);

    await _unitOfWork.SaveChangesAsync(cancellationToken);
    if (location != null)
        await _addressInput.ConsumePreviewAsync(dto.PreviewToken!.Value, cancellationToken);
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

}
