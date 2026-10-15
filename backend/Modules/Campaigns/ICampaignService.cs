namespace es.Services
{
    public interface ICampaignService
    {
        // Campaign
        Task<PagedResult<CampaignResponseDto>> GetAllCampaigns(QueryCampaignDto dto);

        Task<CampaignDetailResponseDto> GetCampaignById(int id);

        Task<CampaignResponseDto> CreateCampaign(
            CreateCampaignDto dto);

        Task<CampaignResponseDto> UpdateCampaign(
            int id,
            UpdateCampaignDto dto);

        Task DeleteCampaign(int id);

        Task ActivateCampaign(int id);

        Task DeactivateCampaign(int id);


        // Campaign Image
        Task<UploadImagesResponseDto> AddCampaignImage(
            int id,
            AddCampaignImageDto dto);

        Task DeleteCampaignImage(
            int id,
            int imageId);


        // Campaign Promotion
        Task<IEnumerable<PromotionResponseDto>> GetCampaignPromotions(
            int id);

        Task AddPromotionToCampaign(
            int id,
            int promotionId);

        Task RemovePromotionFromCampaign(
            int id,
            int promotionId);
    }
}