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
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public UserAddressService(IUserAddressRepository userAddressRepository, ICurrentUserService currentUserService, IUnitOfWork unitOfWork, IMapper mapper)
    {
        _userAddressRepository = userAddressRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<List<UserAddressResponseDto>> GetUserAddresses()
    {
        var userId = _currentUserService.UserId;
        var addresses = _userAddressRepository.GetUserAddressesByUserIdAsync(userId);
        return _mapper.Map<List<UserAddressResponseDto>>(addresses);

    }
    public async Task<UserAddressResponseDto> AddUserAddressAsync(CreateUserAddressDto dto)
    {
        //check valid country
        var country = await _countryRepository.GetByIDAsync(dto.CountryId);
        if (country == null) throw new NotFoundException("Không tìm thấy quốc gia/ vùng lãnh thổ này.");
        //check if it is Vietnam
        if (country.CountryName == "Vietnam")
        {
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

            if (ward.ProvinceId != dto.CountryId)
                throw new ValidationException(
                    "Ward does not belong to the selected province.");
        }
        //if its not Vietnam
        if (dto.ProvinceID != null || dto.WardID != null)
            throw new ValidationException(
                "ProvinceID and WardID are only used for Vietnam.");
        if (dto.StateProvince == null) throw new ValidationException("State/province cant be null.");
        if (dto.City == null) throw new ValidationException("City cant be null.");
        if (dto.PostalCode == null) throw new ValidationException("Postal code cant be null.");
        //take the user information and inject to the dto
        var userId = _currentUserService.UserId;

         var addedUserDto = new
        {
            dto,
            userId = userId
        };
        //map dto->entity and add it to db
        var userAddressMapping = _mapper.Map<UserAddress>(addedUserDto);
        var userAddress = await _userAddressRepository.AddAsync(userAddressMapping);
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<UserAddressResponseDto>(userAddress);

    }

    public async Task ToggleUserAddressDefaultAsync(int addressId)
    {
        int userId = _currentUserService.UserId;
        var defaultAddress = await _userAddressRepository.GetCurrentDefaultAddressAsync();
        if(defaultAddress != null)
        {
            defaultAddress.IsDefault = false;
        }
        var address = await _userAddressRepository.GetByIDAsync(addressId);
        if(address == null) throw new NotFoundException("Không tìm thấy thông tin địa chỉ này.");
        address.IsDefault = true;
        await _unitOfWork.SaveChangesAsync();
    }
    public async Task UpdateUserAddressByIdAsync(int addressId, UpdateUserAddressDto dto)
    {
        var address = await _userAddressRepository.GetByIDAsync(addressId);
        if(address == null) throw new NotFoundException("không tìm thấy thông tin địa chỉ này.");
        if(dto.CountryName != address.CountryName) throw new BadRequestException("thông tin quốc gia không thể bị chỉnh sửa, vui lòng tạo thông tin địa chỉ mới nếu muốn đổi quốc gia.");
        if (dto.CountryName == "Vietnam")
        {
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
        if (dto.ProvinceID != null || dto.WardID != null)
            throw new ValidationException(
                "ProvinceID and WardID are only used for Vietnam.");
        if (dto.StateProvince == null) throw new ValidationException("State/province cant be null.");
        if (dto.City == null) throw new ValidationException("City cant be null.");
        if (dto.PostalCode == null) throw new ValidationException("Postal code cant be null.");
         var userId = _currentUserService.UserId;

         var addedUserDto = new
        {
            dto,
            userId = userId
        };
        //map dto->entity and add it to db
        var userAddressMapping = _mapper.Map<UserAddress>(addedUserDto);
        await _userAddressRepository.UpdateAsync(userAddressMapping);
        await _unitOfWork.SaveChangesAsync();
    }
    public async Task DeleteUserAddressByIdAsync(int addressId)
    {
        var address = await _userAddressRepository.GetByIDAsync(addressId);
        if(address == null) throw new NotFoundException("không tìm thấy thông tin địa chỉ này.");
        await _userAddressRepository.DeleteByIdAsync(addressId);
    }
}
