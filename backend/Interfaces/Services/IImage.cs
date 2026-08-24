public interface IImageService
{
    public Task<UploadProductImagesResponseDto> UploadProductImages(int productID,List<UploadProductImageDto> productImageDto,string folder);
    public Task<List<UploadImageToCloudDto>> GetProductImages(int productID);
    public Task<ImageUploadCoreDto> UploadImagesCore(List<IFormFile> files,string folder);
    public Task ChangePrimaryImg(int productImageID, int productID);
    public Task<UploadCommentImagesResponseDto> UploadCommentImagesAsync(int commentId, List<IFormFile> files,string folder);
    public Task DeleteProductImage(int productImageID);
}