using AutoMapper;
using ef;
using es;

public class ProductOptionProfile : Profile
{
    public ProductOptionProfile()
    {
        CreateMap<CreateProductOptionDto, ProductOptions>();
        CreateMap<UpdateProductOptionDto, ProductOptions>();
        CreateMap<ProductOptions, ProductOptionResponseDto>();
    }
}