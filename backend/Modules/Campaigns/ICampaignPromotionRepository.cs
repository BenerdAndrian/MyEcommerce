using es;

public interface ICampaingPromotionRepository : IBaseRepository<CampaignPromotion>
{
    Task<List<CampaignPromotion>>GetAllPromotionByCampaignId(int campaignId);
}