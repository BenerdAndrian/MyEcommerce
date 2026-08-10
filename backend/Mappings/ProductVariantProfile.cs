using AutoMapper;
using ef;
using es;

public class ProductVariantProfile : Profile
{
    public ProductVariantProfile()
    {
        CreateMap<CreateProductVariantDto, ProductVariants>();
        CreateMap<UpdateProductVariantDto, ProductVariants>();
        CreateMap<ProductVariants, ProductVariantResponseDto>();
        CreateMap<ProductVariants, ProductVariantResponseDto>().ForMember(
            dest => dest.OptionValues,
            opt => opt.MapFrom(src=>src.ProductVariantValues.Select(x => x.OptionValue))
        );
    }
}