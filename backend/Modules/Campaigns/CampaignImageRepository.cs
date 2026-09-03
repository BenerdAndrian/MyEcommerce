using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CampaignImageRepository
    : BaseRepository<CampaignImage>,
      ICampaignImageRepository
{
    private readonly StoreDbContext _context;

    public CampaignImageRepository(StoreDbContext context)
        : base(context)
    {
       
    }

    public async Task<CampaignImage?>
        GetCampaignImageByIdAsync(int campaignImageId)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x =>
                x.CampaignImageId == campaignImageId);
    }

    public async Task<List<CampaignImage>>
        GetByCampaignIdAsync(int campaignId)
    {
        return await _dbSet
            .Where(x => x.CampaignId == campaignId)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task DeleteImageByCampaignImageIdAsync(
        int campaignImageId)
    {
        var image = await _dbSet
            .FirstOrDefaultAsync(x =>
                x.CampaignImageId == campaignImageId);

        if (image != null)
        {
            _dbSet.Remove(image);
        }
    }

    public async Task DeleteAllImageByCampaignIdAsync(
        int campaignId)
    {
        var images = await _dbSet
            .Where(x => x.CampaignId == campaignId)
            .ToListAsync();

        _dbSet.RemoveRange(images);
    }
}