using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;

// Chứng từ mua hàng trên Cloudinary (quyết định user 2026-10-21 §12.6): resource type "raw" + delivery type
// "authenticated" → không có URL công khai; tải bằng link ký của Download API, hết hạn sau vài phút.
// "raw" (không phải "image") để PDF/XML được giữ nguyên byte và không dính chặn giao PDF của tài khoản miễn phí.
public class CloudinaryPrivateDocumentStorage : IPrivateDocumentStorage
{
    private const string ResourceType = "raw";
    private const string DeliveryType = "authenticated";

    private readonly CloudinarySettings _settings;
    private readonly Lazy<Cloudinary> _cloudinary;

    // ⚙️ Polly: chỉ lỗi mạng / 5xx / 429 mới thử lại (lỗi do file → 400 ngay)
    private readonly ResiliencePipeline _retry = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromSeconds(2),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            ShouldHandle = new PredicateBuilder().Handle<HttpRequestException>().Handle<TaskCanceledException>()
        })
        .Build();

    public CloudinaryPrivateDocumentStorage(IOptions<CloudinarySettings> options)
        : this(options, null)
    {
    }

    internal CloudinaryPrivateDocumentStorage(IOptions<CloudinarySettings> options, Cloudinary? client)
    {
        _settings = options.Value;
        _cloudinary = new Lazy<Cloudinary>(() => client ?? new Cloudinary(new Account(_settings.CloudName, _settings.ApiKey, _settings.ApiSecret)));
    }

    // Fail closed: thiếu khóa thì không tải lên / không cấp link (không rơi về chế độ công khai)
    private Cloudinary Client
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_settings.CloudName) || string.IsNullOrWhiteSpace(_settings.ApiKey) || string.IsNullOrWhiteSpace(_settings.ApiSecret))
                throw new InvalidOperationException("CloudinarySettings chưa cấu hình đủ (CloudName/ApiKey/ApiSecret) cho kho chứng từ riêng tư.");
            return _cloudinary.Value;
        }
    }

    public async Task<StoredDocumentRef> UploadAsync(Stream content, string fileName, string format, string folder, CancellationToken cancellationToken = default)
    {
        var client = Client;
        // Public id ngẫu nhiên (không lộ tên file / số hóa đơn trên kho), giữ đuôi để file tải về mở được
        var publicId = $"{Guid.NewGuid():N}.{format}";

        // SDK đóng stream sau mỗi HTTP request. Giữ một bản byte trong phạm vi lần upload,
        // mỗi retry dùng stream riêng trên cùng buffer; caller vẫn sở hữu stream đầu vào.
        // PurchaseDocumentService đã kiểm MaxFileSizeBytes (mặc định 10 MB) trước khi gọi.
        await using var payload = new MemoryStream();
        if (content.CanSeek)
            content.Position = 0;
        await content.CopyToAsync(payload, cancellationToken);

        return await _retry.ExecuteAsync(async ct =>
        {
            await using var attempt = new MemoryStream(payload.GetBuffer(), 0, checked((int)payload.Length), writable: false);

            var result = await client.UploadAsync(new RawUploadParams
            {
                File = new FileDescription(fileName, attempt),
                Folder = folder,
                PublicId = publicId,
                Type = DeliveryType,
                Overwrite = false
            }, ResourceType, ct);

            if (result.Error != null)
            {
                var status = (int)result.StatusCode;
                if (status >= 500 || status == 429)
                    throw new HttpRequestException(result.Error.Message);
                throw new BadRequestException($"Không tải được chứng từ '{fileName}': {result.Error.Message}");
            }

            return new StoredDocumentRef(result.PublicId, ResourceType, DeliveryType);
        }, cancellationToken);
    }

    public string CreateDownloadUrl(StoredDocumentRef document, string downloadFileName, DateTime expiresAt)
    {
        var unixExpiry = new DateTimeOffset(DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc)).ToUnixTimeSeconds();
        // Download API: URL ký bằng ApiSecret, Cloudinary từ chối sau expires_at
        return Client.DownloadPrivate(document.PublicId, attachment: true, format: "", type: document.DeliveryType,
            expiresAt: unixExpiry, resourceType: document.ResourceType, targetFilename: downloadFileName);
    }

    public async Task DeleteAsync(StoredDocumentRef document, CancellationToken cancellationToken = default)
    {
        // SDK 1.29.2 DestroyAsync không nhận token: chặn trước khi bắt đầu side effect.
        cancellationToken.ThrowIfCancellationRequested();
        var result = await Client.DestroyAsync(new DeletionParams(document.PublicId)
        {
            ResourceType = Enum.Parse<CloudinaryDotNet.Actions.ResourceType>(document.ResourceType, ignoreCase: true),
            Type = document.DeliveryType,
            Invalidate = true
        });

        if (result.Error == null && result.Result is "ok" or "not found")
            return;
        throw new HttpRequestException($"Cloudinary không xóa được chứng từ {document.PublicId}: {result.Error?.Message ?? result.Result ?? "không rõ kết quả"}");
    }
}
