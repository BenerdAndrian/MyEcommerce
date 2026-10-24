using AutoMapper;
using es;

public class CampaignProfile : Profile
{
    public CampaignProfile()
    {
        CreateMap<CreateCampaignDto, Campaign>()
            .ForMember(x => x.Id, opt => opt.Ignore())
            .ForMember(x => x.CreatedAt, opt => opt.Ignore())
            .ForMember(x => x.UpdatedAt, opt => opt.Ignore())
            .ForMember(x => x.CampaignPromotions, opt => opt.Ignore());

        CreateMap<Campaign, CampaignResponseDto>()
            .ForMember(x => x.CampaignId, opt => opt.MapFrom(x => x.Id));

        // Campaign không có navigation ảnh: ảnh gán ở CampaignService.GetCampaignById (s15s)
        CreateMap<Campaign, CampaignDetailResponseDto>()
            .ForMember(x => x.CampaignId, opt => opt.MapFrom(x => x.Id))
            .ForMember(x => x.Images, opt => opt.Ignore())
            .ForMember(x => x.Promotions, opt => opt.MapFrom(x =>
                x.CampaignPromotions
                    .Where(p => p.Promotion != null)
                    .Select(p => p.Promotion)))
            .ForMember(x => x.ImageUrls, opt => opt.Ignore());
    }
}
