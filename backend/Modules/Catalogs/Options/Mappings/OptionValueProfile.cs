using AutoMapper;
using es;

public class OptionValueProfile : Profile
{
    public OptionValueProfile()
    {
        // SortOrder do service gán (cuối danh sách)
        CreateMap<CreateOptionValueDto, OptionValue>()
            .ForMember(x => x.SortOrder, opt => opt.Ignore())
            .ForMember(x => x.OptionTemplateValueId, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.ProductOptions, opt => opt.Ignore())
            .ForMember(x => x.ProductVariantValues, opt => opt.Ignore());
        // Không đổi option cha khi sửa value
        CreateMap<UpdateOptionValueDto, OptionValue>()
            .ForMember(x => x.OptionTemplateValueId, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.ProductOptionID, opt => opt.Ignore())
            .ForMember(x => x.ProductOptions, opt => opt.Ignore())
            .ForMember(x => x.ProductVariantValues, opt => opt.Ignore());
        CreateMap<OptionValue, OptionValueResponseDto>()
            .ForMember(x => x.OptionValueID, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.ProductOptionName, opt => opt.MapFrom(x => x.ProductOptions.OptionName));
    }
}