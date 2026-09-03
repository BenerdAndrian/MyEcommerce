using es;
using Microsoft.AspNetCore.Mvc.RazorPages;

public interface ICampaignRepository : IBaseRepository<Campaign>
{
    Task<Campaign?> GetCampaignByIdAsync(int campaignId);

    Task<Campaign?> GetCampaignNameAsync(string title);

    Task DeleteCampaignByIdAsync(int campaignId);

    Task<PagedResult<CampaignResponseDto>> GetAllCampaignsAsync(
        QueryCampaignDto query);
}