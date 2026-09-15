using AutoMapper;

public class PackagingSpecProfile : Profile
{
    public PackagingSpecProfile()
    {
       CreateMap<PackagingSpec, PackagingResponseDto>() .ForMember( dest => dest.PackagingId, opt => opt.MapFrom(src => src.Id));
        
    }
}

