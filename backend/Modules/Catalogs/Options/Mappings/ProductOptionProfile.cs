using AutoMapper;
using ef;
using es;

public class ProductOptionProfile : Profile
{
    public ProductOptionProfile()
    {
        // DTO dùng "Name", entity dùng "OptionName"; ProductID do service gán theo route
        CreateMap<CreateProductOptionDto, ProductOptions>()
            .ForMember(x => x.OptionName, opt => opt.MapFrom(x => x.Name))
            .ForMember(x => x.SortOrder, opt => opt.Ignore())
            .ForMember(x => x.OptionTemplateId, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.ProductID, opt => opt.Ignore())
            .ForMember(x => x.Product, opt => opt.Ignore())
            .ForMember(x => x.OptionValues, opt => opt.Ignore());
        CreateMap<UpdateProductOptionDto, ProductOptions>()
            .ForMember(x => x.OptionName, opt => opt.MapFrom(x => x.Name))
            .ForMember(x => x.SortOrder, opt => opt.Ignore())
            .ForMember(x => x.OptionTemplateId, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.ProductID, opt => opt.Ignore())
            .ForMember(x => x.Product, opt => opt.Ignore())
            .ForMember(x => x.OptionValues, opt => opt.Ignore());
        CreateMap<ProductOptions, ProductOptionResponseDto>()
            .ForMember(x => x.ProductOptionID, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.Name, opt => opt.MapFrom(x => x.OptionName))
            .ForMember(x => x.Values, opt => opt.Ignore())
            .ForMember(x => x.TemplateId, opt => opt.MapFrom(x => x.OptionTemplateId));
    }
}