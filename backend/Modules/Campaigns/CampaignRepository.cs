using System.Linq.Expressions;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CampaignRepository
    : BaseRepository<Campaign>,
      ICampaignRepository
{
   

    public CampaignRepository(StoreDbContext context)
        : base(context)
    {
      
    }

    public async Task<Campaign?> GetCampaignByIdAsync(
        int campaignId)
    {
        return await _dbSet.Include(x=>x.CampaignPromotions)
                .ThenInclude(x => x.Promotion)
            .FirstOrDefaultAsync(x =>
                x.Id == campaignId);
    }

    public async Task<Campaign?> GetCampaignNameAsync(
        string title)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x =>
                x.Title == title);
    }


    public async Task DeleteCampaignByIdAsync(
        int campaignId)
    {
        var campaign = await _dbSet
            .FirstOrDefaultAsync(x =>
                x.Id == campaignId);

        if (campaign != null)
        {
            _dbSet.Remove(campaign);
        }
    }

    public async Task<PagedResult<CampaignResponseDto>>
        GetAllCampaignsAsync(QueryCampaignDto query)
    {
        IQueryable<Campaign> campaigns =
            _dbSet.AsNoTracking();

        // FILTER
        campaigns = campaigns.ApplyFilter(query.IsActive.HasValue, x => x.IsActive == query.IsActive);

        // SEARCH
        var search = query.Search?.Trim();
        campaigns = campaigns.ApplyFilter(!string.IsNullOrEmpty(search),x=>x.Title.Contains(search)
        ||
        x.SummaryContent.Contains(search)
        ||
        x.Description.Contains(search));
      

        // SORT
        var sortBy =
            query.SortBy?
                .Trim()
                .ToUpperInvariant();

       campaigns = campaigns.ApplySort(
    query.Descending,
    sortBy,
    new Dictionary<
        string,
        Expression<Func<Campaign, object>>>
    {
        ["TITLE"] = x => x.Title,
        ["STARTEDAT"] = x => x.StartedAt,
        ["ENDEDAT"] = x => x.EndedAt,
        ["CREATEDAT"] = x => x.CreatedAt,
        ["CAMPAIGNID"] = x => x.Id
    },
    x => x.Id);

        return await campaigns
            .Select(x => new CampaignResponseDto
            {
                CampaignId = x.Id,
                Title = x.Title,
                SummaryContent = x.SummaryContent,
                Description = x.Description,
                StartedAt = x.StartedAt,
                EndedAt = x.EndedAt,
                IsActive = x.IsActive,
                CreatedAt = x.CreatedAt
            })
            .ToPagedResultAsync(query.CurrentPage,query.PageSize);
    }
}