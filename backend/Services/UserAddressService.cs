using System.ComponentModel.DataAnnotations;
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

    public UserAddressService(IWardRepository wardRepository,
    IUserRepository userRepository,
IProvinceRepository provinceRepository,
IBaseRepository<Countries> countryRepository, IUserAddressRepository userAddressRepository, ICurrentUserService currentUserService, IUnitOfWork unitOfWork, IMapper mapper)
    {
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
        if(userAddresses ==null || !userAddresses.Any()) return [];
        return userAddresses;

    }

    public async Task<List<UserAddressResponseDto>> GetUserAddressesByUserIdAsync(int userId)
    {
        var user = await _userRepository.GetByIDAsync(userId);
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

    public async Task<UserAddressResponseDto> AddUserAddressAsync(CreateUserAddressDto dto)
    {
        System.Console.WriteLine("vào rồi");
        //check valid country
        var country = await _countryRepository.GetByIDAsync(dto.CountryId);
        if (country == null) throw new NotFoundException("Không tìm thấy quốc gia/ vùng lãnh thổ này.");
        //check if it is Vietnam
        if (country.CountryName == "Vietnam")
        {
            if (dto.StateProvince != null || dto.City != null)
                throw new ValidationException(
                    "StateProvince and City are not used for Vietnam.");
            System.Console.WriteLine("ta nói ne");
            if (dto.ProvinceID == null)
                throw new ValidationException("Province is required.");

            if (dto.WardID == null)
                throw new ValidationException("Ward is required.");

            var province = await _provinceRepository
                .GetByIDAsync(dto.ProvinceID.Value);

            if (province == null)
                throw new ValidationException("Province does not exist.");

            var ward = await _wardRepository
                .GetByIDAsync(dto.WardID.Value);
            System.Console.WriteLine($"ward: {ward.FullName}");
            if (ward == null)
                throw new ValidationException("Ward does not exist.");
            System.Console.WriteLine($"ward.ProvinceId: {ward.ProvinceId}, dto.ProvinceId: {dto.ProvinceID}, {ward.ProvinceId == dto.ProvinceID}");
            if (ward.ProvinceId != dto.ProvinceID)
                throw new ValidationException(
                    "Ward does not belong to the selected province.");
        }
        else
        {
            System.Console.WriteLine("haha");
            //if its not Vietnam
            if (dto.ProvinceID != null || dto.WardID != null)
                throw new ValidationException(
                    "ProvinceID and WardID are only used for Vietnam.");
            if (dto.StateProvince == null) throw new ValidationException("State/province cant be null.");
            if (dto.City == null) throw new ValidationException("City cant be null.");
            if (dto.PostalCode == null) throw new ValidationException("Postal code cant be null.");
        }
        if (dto.IsDefault)
        {
            var defaultAddress = await _userAddressRepository.GetCurrentDefaultAddressAsync();
            if (defaultAddress != null)
            {
                defaultAddress.IsDefault = false;
            }
        }

        //take the user information and inject to the dto
        var userId = _currentUserService.UserId;


        //map dto->entity and add it to db
        var userAddressMapping = _mapper.Map<UserAddress>(dto);
        userAddressMapping.UserID = userId;
        var userAddress = await _userAddressRepository.AddAsync(userAddressMapping);
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<UserAddressResponseDto>(userAddress);

    }

    public async Task ToggleUserAddressDefaultAsync(int addressId)
    {
        int userId = _currentUserService.UserId;
        var defaultAddress = await _userAddressRepository.GetCurrentDefaultAddressAsync();
        if (defaultAddress != null)
        {
            defaultAddress.IsDefault = false;
        }
        var address = await _userAddressRepository.GetByIDAsync(addressId);
        if (address == null) throw new NotFoundException("Không tìm thấy thông tin địa chỉ này.");
        address.IsDefault = true;
        await _unitOfWork.SaveChangesAsync();
    }
    public async Task UpdateUserAddressByIdAsync(int addressId, UpdateUserAddressDto dto)
    {
        var address = await _userAddressRepository.GetByIDAsync(addressId);
        if (address == null) throw new NotFoundException("không tìm thấy thông tin địa chỉ này.");
        if (dto.CountryId != address.CountryId) throw new BadRequestException("thông tin quốc gia không thể bị chỉnh sửa, vui lòng tạo thông tin địa chỉ mới nếu muốn đổi quốc gia.");
        var country = await _countryRepository.GetByIDAsync(dto.CountryId);
        if (country == null) throw new NotFoundException("khong tim thay thong tin quoc gia tren.");
        if (country.CountryName == "Vietnam")
        {
            if (dto.StateProvince != null || dto.City != null)
                throw new ValidationException(
                    "StateProvince and City are not used for Vietnam.");
            if (dto.ProvinceID == null)
                throw new ValidationException("Province is required.");

            if (dto.WardID == null)
                throw new ValidationException("Ward is required.");

            var province = await _provinceRepository
                .GetByIDAsync(dto.ProvinceID.Value);

            if (province == null)
                throw new ValidationException("Province does not exist.");

            var ward = await _wardRepository
                .GetByIDAsync(dto.WardID.Value);

            if (ward == null)
                throw new ValidationException("Ward does not exist.");

            if (ward.ProvinceId != dto.ProvinceID)
                throw new ValidationException(
                    "Ward does not belong to the selected province.");
        }
        //if its not Vietnam
        else
        {
            if (dto.ProvinceID != null || dto.WardID != null)
                throw new ValidationException(
                    "ProvinceID and WardID are only used for Vietnam.");
            if (dto.StateProvince == null) throw new ValidationException("State/province cant be null.");
            if (dto.City == null) throw new ValidationException("City cant be null.");
            if (dto.PostalCode == null) throw new ValidationException("Postal code cant be null.");
        }

        if (dto.IsDefault && address.IsDefault != true)
        {
            var defaultAddress = await _userAddressRepository.GetCurrentDefaultAddressAsync();
            if (defaultAddress != null)
            {
                defaultAddress.IsDefault = false;
            }
        }

        var userId = _currentUserService.UserId;

        if (!dto.IsDefault && address.IsDefault)
        {
            var addresses = await _userAddressRepository.GetUserAddressesByUserIdAsync(userId);
            if (addresses.Count <= 1) throw new BadRequestException("danh sách thông tin nhận hàng phải luôn có ít nhất một thông tin đặt làm mặc định.");
            var rests = addresses.Where(x => x.AddressID != addressId).ToList();
            rests[0].IsDefault = true;
        }
        //map dto->entity and add it to db
        address.ReceiverName = dto.ReceiverName;
        address.ReceiverPhone = dto.ReceiverPhone;
        address.StateProvince = dto.StateProvince ?? null;
        address.ProvinceID = dto.ProvinceID ?? null;
        address.PostalCode = dto.PostalCode ?? null;
        address.City = dto.City ?? null;
        address.AddressDetail = dto.AddressDetail;
        address.IsDefault = dto.IsDefault;
        address.UserID = userId;
        System.Console.WriteLine("lego");
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteUserAddressByIdAsync(int addressId)
    {
        var userId = _currentUserService.UserId;
        var addresses = await _userAddressRepository.GetUserAddressesByUserIdAsync(userId);
        var address = await _userAddressRepository.GetByIDAsync(addressId);
        if (address.IsDefault && addresses.Any()) addresses[0].IsDefault = true;
        if (address == null) throw new NotFoundException("không tìm thấy thông tin địa chỉ này.");
        await _userAddressRepository.DeleteByIdAsync(addressId);
        await _unitOfWork.SaveChangesAsync();
    }
}
