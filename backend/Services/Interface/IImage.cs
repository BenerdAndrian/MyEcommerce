public interface IImageService
{
    public Task<UploadProductImagesResponseDto> UploadProductImages(int productID,List<UploadProductImageDto> productImageDto);
    public Task<List<UploadImageToCloudDto>> GetProductImages(int productID);

    public Task DeleteProductImage(int productImageID);
}