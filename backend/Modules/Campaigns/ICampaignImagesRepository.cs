using es;

public interface ICampaignImageRepository
    : IBaseRepository<CampaignImage>
{
    Task<CampaignImage?> GetCampaignImageByIdAsync(
        int campaignImageId);

    Task<List<CampaignImage>> GetByCampaignIdAsync(
        int campaignId);

    Task DeleteImageByCampaignImageIdAsync(
        int campaignImageId);

    Task DeleteAllImageByCampaignIdAsync(
        int campaignId);
}