using AutoMapper;
using es;

public class LocationProfile : Profile
{
    public LocationProfile()
    {
        CreateMap<Countries, CountryDto>().ForMember(dest=>
        dest.FullName,
        opt=>opt.MapFrom(src=>src.CountryName)
        )
        .ForMember(dest => dest.CountryId, opt => opt.MapFrom(src => src.Id));

        CreateMap<Province,FirstUnitLocationDto>().ForMember(dest=>
        dest.FirstUnitLocationId,
        opt=>opt.MapFrom(src=>src.Id)
        )
        .ForMember(dest=>dest.FirstUnitLocationName,
        opt=>opt.MapFrom(src=>src.FullName)
        );

        CreateMap<Ward,SecondUnitLocationDto>().ForMember(dest=>
        dest.SecondUnitLocationId,
        opt=>opt.MapFrom(src=>src.Id)
        )
        .ForMember(dest=>dest.SecondUnitLocationName,
        opt=>opt.MapFrom(src=>src.FullName)
        );
    
    }
}