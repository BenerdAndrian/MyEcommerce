using AutoMapper;
using ef;
using es;

public class ProductProfile : Profile
{
    public ProductProfile()
    {
        CreateMap<CreateProductOptionDto, ProductOptions>();
        CreateMap<UpdateProductOptionDto, ProductOptions>();
        CreateMap<ProductOptions, ProductOptionResponseDto>();
    }
}