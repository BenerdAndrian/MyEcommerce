
using AutoMapper;

public class ParcelProfile : Profile
{
    public ParcelProfile()
    {
        CreateMap<Parcel, ParcelResponseDto>();

        CreateMap<CreateParcelDto, Parcel>();
    }
}

