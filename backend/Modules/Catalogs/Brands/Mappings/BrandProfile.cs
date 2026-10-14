using AutoMapper;

public class BrandProfile : Profile
{
    public BrandProfile()
    {
        // DTO dùng "Name", entity dùng "BrandName": trước đây tên brand không bao giờ được map
        CreateMap<CreateBrandDto, Brand>()
            .ForMember(x => x.BrandName, opt => opt.MapFrom(x => x.Name))
            .ForMember(x => x.IsActive, opt => opt.MapFrom(_ => true))
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore())
            .ForMember(x => x.Products, opt => opt.Ignore());

        CreateMap<UpdateBrandDto, Brand>()
            .ForMember(x => x.BrandName, opt => opt.MapFrom(x => x.Name))
            .ForMember(x => x.IsActive, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore())
            .ForMember(x => x.Products, opt => opt.Ignore());

        CreateMap<Brand, BrandResponseDto>()
            .ForMember(x => x.Name, opt => opt.MapFrom(x => x.BrandName))
            .ForMember(x => x.ProductCount, opt => opt.MapFrom(x => x.Products.Count));
    }
}