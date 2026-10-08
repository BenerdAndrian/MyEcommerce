namespace Features.AfterSales.Contracts;

public interface IAfterSaleImageService
{
    Task<UploadImagesResponseDto> UploadAfterSaleRequestImagesAsync(
        int afterSaleId,
        List<IFormFile> files,
        string folder);
}