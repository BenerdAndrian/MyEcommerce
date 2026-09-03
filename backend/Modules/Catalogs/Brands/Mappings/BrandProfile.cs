using AutoMapper;

public class BrandProfile : Profile
{
    public BrandProfile()
    {
        CreateMap<CreateBrandDto, Brand>();

        CreateMap<UpdateBrandDto, Brand>();

        CreateMap<Brand, BrandResponseDto>();
    }
}