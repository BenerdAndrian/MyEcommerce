using AutoMapper;
using es;

public class WarehouseProfile : Profile
{
    public WarehouseProfile()
    {
        CreateMap<Warehouse, WarehouseResponseDto>()
            .ForMember(
                dest => dest.WarehouseID,
                opt => opt.MapFrom(src => src.Id))
            .ForMember(x => x.ProvinceName, opt => opt.MapFrom(x => x.Province != null ? x.Province.FullName : null))
            .ForMember(x => x.WardName, opt => opt.MapFrom(x => x.Ward != null ? x.Ward.FullName : null))
            .ForMember(x => x.CountryName, opt => opt.MapFrom(x => x.Country != null ? x.Country.CountryName : null))
            .ForMember(x => x.CountryCode, opt => opt.MapFrom(x => x.Country != null ? x.Country.CountryCode : null));

        CreateMap<CreateWarehouseDto, Warehouse>()
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.Province, opt => opt.Ignore())
            .ForMember(x => x.Ward, opt => opt.Ignore())
            .ForMember(x => x.Country, opt => opt.Ignore())
            .ForMember(x => x.GeocodedAt, opt => opt.Ignore())
            .ForMember(x => x.GeocodingProvider, opt => opt.Ignore())
            .ForMember(x => x.GeocodingConfidence, opt => opt.Ignore())
            .ForMember(x => x.GeocodingAccuracy, opt => opt.Ignore())
            .ForMember(x => x.GeocodingSource, opt => opt.Ignore())
            .ForMember(x => x.AcceptsOnlineOrders, opt => opt.Ignore());

        CreateMap<UpdateWarehouseDto, Warehouse>()
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.Province, opt => opt.Ignore())
            .ForMember(x => x.Ward, opt => opt.Ignore())
            .ForMember(x => x.Country, opt => opt.Ignore())
            .ForMember(x => x.GeocodedAt, opt => opt.Ignore())
            .ForMember(x => x.GeocodingProvider, opt => opt.Ignore())
            .ForMember(x => x.GeocodingConfidence, opt => opt.Ignore())
            .ForMember(x => x.GeocodingAccuracy, opt => opt.Ignore())
            .ForMember(x => x.GeocodingSource, opt => opt.Ignore())
            .ForMember(x => x.AcceptsOnlineOrders, opt => opt.Ignore());
    }
}