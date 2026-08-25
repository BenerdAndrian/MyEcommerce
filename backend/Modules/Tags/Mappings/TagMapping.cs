using AutoMapper;
using es;

public class TagProfile : Profile
{
    public TagProfile()
    {
        CreateMap<Tag, TagResponseDto>();
        CreateMap<Tag, TagDetailsResponseDto>();
        CreateMap<CreateTagDto, Tag>();
    }
}