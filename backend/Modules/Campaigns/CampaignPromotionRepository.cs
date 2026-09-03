using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CampaignPromotionRepository
    : BaseRepository<CampaignPromotion>,
      ICampaingPromotionRepository
{
   

    public CampaignPromotionRepository(StoreDbContext context)
        : base(context)
    {
      
    }
    public async Task<List<CampaignPromotion>>GetAllPromotionByCampaignId(int campaignId)
    {
        return await _dbSet.Where(x=>x.CampaignId == campaignId).ToListAsync();
    }
}