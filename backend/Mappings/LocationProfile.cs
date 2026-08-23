using AutoMapper;
using es;

public class LocationProfile : Profile
{
    public LocationProfile()
    {
        CreateMap<Countries, CountryDto>().ForMember(dest=>
        dest.FullName,
        opt=>opt.MapFrom(src=>src.CountryName)
        );

        CreateMap<Province,FirstUnitLocationDto>().ForMember(dest=>
        dest.FirstUnitLocationId,
        opt=>opt.MapFrom(src=>src.ProvinceId)
        )
        .ForMember(dest=>dest.FirstUnitLocationName,
        opt=>opt.MapFrom(src=>src.FullName)
        );

        CreateMap<Ward,SecondUnitLocationDto>().ForMember(dest=>
        dest.SecondUnitLocationId,
        opt=>opt.MapFrom(src=>src.WardId)
        )
        .ForMember(dest=>dest.SecondUnitLocationName,
        opt=>opt.MapFrom(src=>src.FullName)
        );
    
    }
}