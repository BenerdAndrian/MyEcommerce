using AutoMapper;

public class UserAddressProfile : Profile
{
    public UserAddressProfile()
    {
        CreateMap<UserAddress, UserAddressResponseDto>();
        CreateMap<CreateUserAddressDto, UserAddress>();
        CreateMap<UpdateUserAddressDto, UserAddress>();
    }
}