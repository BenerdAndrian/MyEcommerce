using AutoMapper;
using es;

public class RatingProfile : Profile
{
    public RatingProfile()
    {
        CreateMap<UserRating, RatingResponseDto>()
            .ForMember(x => x.RatingID, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.Score, opt => opt.MapFrom(x => x.RatingLevel))
            .ForMember(x => x.Username, opt => opt.MapFrom(x => x.User.UserName))
            .ForMember(x => x.AvatarUrl, opt => opt.MapFrom(x => x.User.AvatarUrl));
    }
}
