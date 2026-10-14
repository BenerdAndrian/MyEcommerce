using AutoMapper;
using es;

public class RankProfile : Profile
{
    public RankProfile()
    {
        // IsActive do RankService gán
        CreateMap<CreateRankDto, Rank>()
            .ForMember(x => x.IsActive, opt => opt.Ignore())
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.UserRanks, opt => opt.Ignore());

        CreateMap<Rank, RankResponseDto>()
            .ForMember(x => x.RankId, opt => opt.MapFrom(x => x.Id));

        CreateMap<UserRank, UserRankResponseDto>()
            .ForMember(x => x.UserRankId, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.Username, opt => opt.MapFrom(x => x.User.UserName))
            .ForMember(x => x.RankName, opt => opt.MapFrom(x => x.Rank.RankName))
            .ForMember(x => x.ExpireAt, opt => opt.MapFrom(x => x.ExpiredAt ?? default));
    }
}
