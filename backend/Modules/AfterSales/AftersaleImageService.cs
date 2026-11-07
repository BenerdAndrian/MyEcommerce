using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

// Ảnh minh chứng đổi / trả trên kho riêng tư (IPrivateDocumentStorage, cùng kho với ảnh chat / chứng từ).
// Ảnh cũ trước 2026-11-07 (DeliveryType null) vẫn là URL công khai và được trả nguyên.
public class AfterSaleImageService(
    IAfterSaleImageRepository afterSaleImageRepository,
    IPrivateDocumentStorage storage,
    IUnitOfWork unitOfWork,
    IOptions<AfterSalePhotoOptions> options,
    TimeProvider timeProvider,
    ILogger<AfterSaleImageService> logger) : IAftersaleImageService
{
    private readonly AfterSalePhotoOptions _options = options.Value;

    public async Task EnsureValidAsync(IReadOnlyCollection<IFormFile>? files, CancellationToken cancellationToken = default)
    {
        if (files is not { Count: > 0 })
            return;
        if (files.Count > _options.MaxImages)
            throw new BadRequestException($"Tối đa {_options.MaxImages} ảnh cho một yêu cầu.");
        foreach (var file in files)
            await FormatAsync(file, cancellationToken);
    }

    public async Task UploadAfterSaleImagesAsync(int afterSaleId, IReadOnlyCollection<IFormFile> files, CancellationToken cancellationToken = default)
    {
        if (files.Count == 0)
            return;
        await EnsureValidAsync(files, cancellationToken);

        var uploaded = new List<AfterSaleImages>();
        try
        {
            foreach (var file in files)
            {
                var format = await FormatAsync(file, cancellationToken);
                await using var stream = file.OpenReadStream();
                var stored = await storage.UploadAsync(stream, $"after-sale.{format}", format, _options.Folder, cancellationToken);
                uploaded.Add(new AfterSaleImages
                {
                    AfterSaleId = afterSaleId,
                    // Không có URL công khai: chỉ tham chiếu kho, link xem ký lúc đọc
                    ImageUrl = "",
                    PublicId = stored.PublicId,
                    ResourceType = stored.ResourceType,
                    DeliveryType = stored.DeliveryType
                });
            }

            await afterSaleImageRepository.AddRangeAsync(uploaded);
            await unitOfWork.SaveChangesAsync();
        }
        catch (Exception error) when (error is not BadRequestException)
        {
            // Bù trừ: file đã lên kho nhưng không ghi được DB (hoặc lần tải sau lỗi) → xóa, không để file mồ côi
            foreach (var image in uploaded)
            {
                try { await storage.DeleteAsync(Ref(image), CancellationToken.None); }
                catch (Exception ex) { logger.LogWarning(ex, "Không xóa được ảnh đổi / trả {PublicId} sau lỗi.", image.PublicId); }
            }
            // Yêu cầu đã lưu trước bước này (file đã kiểm hợp lệ): lỗi kho không làm hỏng yêu cầu — ghi log để xử lý,
            // khách vẫn thấy yêu cầu (không ảnh) và bổ sung qua chat; như hành vi cũ khi tải ảnh lỗi
            logger.LogError(error, "Không lưu được ảnh minh chứng của yêu cầu đổi / trả {AfterSaleId}.", afterSaleId);
        }
    }

    public async Task<List<string>> GetImageUrlsAsync(int afterSaleId)
    {
        var images = await afterSaleImageRepository.GetAllAsync(q => q.Where(x => x.AfterSaleId == afterSaleId).OrderBy(x => x.Id));
        var expiresAt = timeProvider.GetUtcNow().UtcDateTime.AddMinutes(Math.Clamp(_options.LinkMinutes, 1, 60));
        return images
            .Select((x, index) => x.DeliveryType == null
                ? x.ImageUrl
                : storage.CreateDownloadUrl(Ref(x), $"yeu-cau-{afterSaleId}-anh-{index + 1}{Path.GetExtension(x.PublicId)}", expiresAt))
            .ToList();
    }

    private async Task<string> FormatAsync(IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length <= 0 || file.Length > _options.MaxFileSizeBytes)
            throw new BadRequestException($"Ảnh rỗng hoặc vượt {_options.MaxFileSizeBytes / (1024 * 1024)} MB.");
        await using var input = file.OpenReadStream();
        var header = new byte[ImageContentRules.HeaderLength];
        var read = await input.ReadAtLeastAsync(header, header.Length, false, cancellationToken);
        return ImageContentRules.Format(file.ContentType, header.AsSpan(0, read));
    }

    private static StoredDocumentRef Ref(AfterSaleImages image) => new(image.PublicId, image.ResourceType!, image.DeliveryType!);
}
