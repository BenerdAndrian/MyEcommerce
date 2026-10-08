namespace Features.Catalog.Products.Contracts;

public interface IProductImageService
{
    Task<UploadProductImagesResponseDto> UploadProductImagesAsync(
        int productId,
        List<UploadProductImageDto> images,
        string folder);

    Task<List<UploadImageToCloudDto>> GetProductImagesAsync(
        int productId);

    Task DeleteProductImageAsync(
        int productImageId);

    Task ChangePrimaryImageAsync(
        int productImageId,
        int productId);
}