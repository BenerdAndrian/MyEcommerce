using AutoMapper;
using ef;
using es;

public class ProductImageProfile : Profile
{
    public ProductImageProfile()
    {
        CreateMap<ProductImage, SuccessUploadProductImageResDto>()
            .ForMember(x => x.ProductImageID, opt => opt.MapFrom(x => x.Id));
    }
}