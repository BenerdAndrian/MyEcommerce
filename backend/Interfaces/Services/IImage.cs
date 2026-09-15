public interface IImageService
{

    Task DeleteCoreAsync<T>(
           IBaseRepository<T> repository,
           int imageId
       ) where T : class, IImageEntity;
    public Task<UploadProductImagesResponseDto> UploadProductImages(int productID, List<UploadProductImageDto> productImageDto, string folder);
    public Task DeleteCampaignImage(int campaignImageId);
    public Task<List<UploadImageToCloudDto>> GetProductImages(int productID);
    public Task<ImageUploadCoreDto> UploadImagesCore(List<IFormFile> files, string folder);
    public Task<UploadImagesResponseDto> UploadCampaignImages(int campaignId, IFormFile file, string folder);
    public Task ChangePrimaryImg(int productImageID, int productID);
    public Task<UploadImagesResponseDto> UploadCommentImagesAsync(int commentId, List<IFormFile> files, string folder);
    public Task DeleteProductImage(int productImageID);
}