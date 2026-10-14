using AutoMapper;
using es;

public class TagProfile : Profile
{
    public TagProfile()
    {
        CreateMap<Tag, TagResponseDto>()
            .ForMember(x => x.TagId, opt => opt.MapFrom(x => x.Id));
        // Products do TagService gán sau khi map
        CreateMap<Tag, TagDetailsResponseDto>()
            .ForMember(x => x.TagId, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.ProductCounts, opt => opt.MapFrom(x => x.ProductTags.Count))
            .ForMember(x => x.Products, opt => opt.Ignore());
        // Tag mới chưa kích hoạt (có API activate riêng)
        CreateMap<CreateTagDto, Tag>()
            .ForMember(x => x.IsActive, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore())
            .ForMember(x => x.ProductTags, opt => opt.Ignore());
    }
}