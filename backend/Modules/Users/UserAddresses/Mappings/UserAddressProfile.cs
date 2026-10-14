using Application.Addresses.DTOs;
using AutoMapper;

public class UserAddressProfile : Profile
{
    public UserAddressProfile()
    {
        CreateMap<UserAddress, UserAddressResponseDto>()
            .ForMember(x => x.AddressID, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.CountryName, opt => opt.MapFrom(x => x.Country != null ? x.Country.CountryName : string.Empty))
            .ForMember(x => x.FirstUnitName, opt => opt.MapFrom(x => x.ProvinceName))
            .ForMember(x => x.SecondUnitName, opt => opt.MapFrom(x => x.WardName));
        CreateMap<CreateUserAddressDto, UserAddress>()
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.UserId, opt => opt.Ignore())
            .ForMember(x => x.User, opt => opt.Ignore())
            .ForMember(x => x.Country, opt => opt.Ignore())
            .ForMember(x => x.ProvinceName, opt => opt.Ignore())
            .ForMember(x => x.WardName, opt => opt.Ignore())
            .ForMember(x => x.GeocodedAt, opt => opt.Ignore())
            .ForMember(x => x.GeocodingProvider, opt => opt.Ignore())
            .ForMember(x => x.GeocodingConfidence, opt => opt.Ignore())
            .ForMember(x => x.GeocodingAccuracy, opt => opt.Ignore())
            .ForMember(x => x.GeocodingSource, opt => opt.Ignore());
        CreateMap<UpdateUserAddressDto, UserAddress>()
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.UserId, opt => opt.Ignore())
            .ForMember(x => x.User, opt => opt.Ignore())
            .ForMember(x => x.Country, opt => opt.Ignore())
            .ForMember(x => x.ProvinceName, opt => opt.Ignore())
            .ForMember(x => x.WardName, opt => opt.Ignore())
            .ForMember(x => x.GeocodedAt, opt => opt.Ignore())
            .ForMember(x => x.GeocodingProvider, opt => opt.Ignore())
            .ForMember(x => x.GeocodingConfidence, opt => opt.Ignore())
            .ForMember(x => x.GeocodingAccuracy, opt => opt.Ignore())
            .ForMember(x => x.GeocodingSource, opt => opt.Ignore());
    }
}