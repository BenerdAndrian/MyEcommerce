namespace Features.Marketing.Campaigns.Contracts;

public interface ICampaignImageService
{
    Task<UploadImagesResponseDto> UploadCampaignImageAsync(
        int campaignId,
        IFormFile file,
        string folder);

    Task DeleteCampaignImageAsync(
        int campaignImageId);
}