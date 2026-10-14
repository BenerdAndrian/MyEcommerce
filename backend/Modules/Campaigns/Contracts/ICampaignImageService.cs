namespace Features.Marketing.Campaigns.Contracts;

public interface ICampaignImageService
{
    Task<UploadImagesResponseDto> UploadCampaignImageAsync(
        int campaignId,
        AddCampaignImageDto dto,
        string folder);

    Task DeleteCampaignImageAsync(
        int campaignImageId);
}