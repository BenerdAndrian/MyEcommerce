public interface IAftersaleImageService
{
    Task<UploadImagesResponseDto> UploadAfterSaleImagesAsync(int afterSaleId, List<IFormFile> files, string foldername);
}