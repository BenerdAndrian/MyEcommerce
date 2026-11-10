using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

// s15v E6a: chứng từ của hồ sơ phát hành (thông báo chấp nhận 01/TB-ĐKĐT, giấy ĐKKD…) trên kho riêng tư — cùng cách kiểm file / tải link ký hạn ngắn
// với chứng từ mua hàng (PurchaseDocumentRules, IPrivateDocumentStorage). Chỉ gỡ được khi hồ sơ chưa duyệt (đã duyệt = bằng chứng của lần duyệt).
public class InvoiceIssuerDocumentOptions
{
    public const string SectionName = "InvoiceIssuerDocuments";
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;
    public int DownloadLinkMinutes { get; set; } = 5;
    public string Folder { get; set; } = "invoice-issuer-documents";
}

public class InvoiceIssuerDocumentUploadDto
{
    public IFormFile? File { get; set; }
    public InvoiceIssuerDocumentKind Kind { get; set; }
    public string? Note { get; set; }
}

public class InvoiceIssuerDocumentDto
{
    public int DocumentId { get; set; }
    public int ProfileId { get; set; }
    public InvoiceIssuerDocumentKind Kind { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string? Note { get; set; }
    public int UploadedByUserId { get; set; }
    public DateTime UploadedAt { get; set; }
    public DateTime? RemovedAt { get; set; }
}

public interface IInvoiceIssuerDocumentService
{
    Task<List<InvoiceIssuerDocumentDto>> GetAsync(int profileId, CancellationToken ct = default);
    Task<InvoiceIssuerDocumentDto> UploadAsync(int profileId, InvoiceIssuerDocumentUploadDto dto, CancellationToken ct = default);
    Task<DocumentDownloadLinkDto> CreateDownloadLinkAsync(int documentId, CancellationToken ct = default);
    Task<InvoiceIssuerDocumentDto> RemoveAsync(int documentId, CancellationToken ct = default);
}

public sealed class InvoiceIssuerDocumentService(
    StoreDbContext db,
    IPrivateDocumentStorage storage,
    IOptions<InvoiceIssuerDocumentOptions> options,
    ICurrentUserService currentUser,
    TimeProvider timeProvider,
    ILogger<InvoiceIssuerDocumentService> logger) : IInvoiceIssuerDocumentService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<List<InvoiceIssuerDocumentDto>> GetAsync(int profileId, CancellationToken ct = default) =>
        (await db.Set<InvoiceIssuerDocument>().AsNoTracking().Where(x => x.ProfileId == profileId).OrderByDescending(x => x.UploadedAt).ToListAsync(ct))
        .Select(ToDto).ToList();

    public async Task<InvoiceIssuerDocumentDto> UploadAsync(int profileId, InvoiceIssuerDocumentUploadDto dto, CancellationToken ct = default)
    {
        var file = dto.File ?? throw new BadRequestException("Cần chọn file chứng từ.");
        if (!Enum.IsDefined(dto.Kind))
            throw new BadRequestException("Loại chứng từ không hợp lệ.");
        if (!await db.Set<InvoiceIssuerProfile>().AnyAsync(x => x.Id == profileId, ct))
            throw new NotFoundException("Không tìm thấy hồ sơ phát hành.");
        var note = dto.Note?.Trim();
        if (note?.Length > 500)
            throw new BadRequestException("Ghi chú tối đa 500 ký tự.");
        // Kiểm loại file theo nội dung (không tin đuôi file) trước khi tải lên → không để file mồ côi trên kho
        var header = new byte[PurchaseDocumentRules.HeaderBytes];
        int read;
        await using (var peek = file.OpenReadStream())
            read = await peek.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        var format = PurchaseDocumentRules.ValidateFile(file.FileName, file.ContentType, file.Length, header.AsSpan(0, read), options.Value.MaxFileSizeBytes);

        StoredDocumentRef stored;
        await using (var content = file.OpenReadStream())
            stored = await storage.UploadAsync(content, PurchaseDocumentRules.SafeFileName(file.FileName), format, options.Value.Folder, ct);
        var document = new InvoiceIssuerDocument
        {
            ProfileId = profileId, Kind = dto.Kind, FileName = PurchaseDocumentRules.SafeFileName(file.FileName),
            ContentType = file.ContentType.Trim().ToLowerInvariant(), SizeBytes = file.Length, Note = string.IsNullOrEmpty(note) ? null : note,
            StoragePublicId = stored.PublicId, StorageResourceType = stored.ResourceType, StorageDeliveryType = stored.DeliveryType,
            UploadedByUserId = currentUser.UserId, UploadedAt = Now
        };
        db.Add(document);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            // Bù trừ: không lưu được bản ghi → xóa file vừa tải (best effort)
            try { await storage.DeleteAsync(stored, CancellationToken.None); }
            catch (Exception cleanup) { logger.LogWarning(cleanup, "Không xóa được chứng từ hồ sơ hóa đơn mồ côi {PublicId}", stored.PublicId); }
            throw;
        }
        return ToDto(document);
    }

    public async Task<DocumentDownloadLinkDto> CreateDownloadLinkAsync(int documentId, CancellationToken ct = default)
    {
        var document = await db.Set<InvoiceIssuerDocument>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == documentId, ct)
                       ?? throw new NotFoundException("Không tìm thấy chứng từ.");
        if (document.RemovedAt != null)
            throw new BadRequestException("Chứng từ đã bị gỡ.");
        var expiresAt = Now.AddMinutes(Math.Clamp(options.Value.DownloadLinkMinutes, 1, 60));
        var url = storage.CreateDownloadUrl(new StoredDocumentRef(document.StoragePublicId, document.StorageResourceType, document.StorageDeliveryType),
            document.FileName, expiresAt);
        // Dấu vết ai xem chứng từ (log, không lưu link)
        logger.LogInformation("User {UserId} lấy link tải chứng từ hồ sơ hóa đơn {DocumentId}, hết hạn {ExpiresAt:o}", currentUser.UserId, documentId, expiresAt);
        return new DocumentDownloadLinkDto { Url = url, ExpiresAt = expiresAt };
    }

    // Gỡ (tải nhầm) khi hồ sơ chưa duyệt: gọi kho trước, ghi DB sau; bản ghi giữ lại để truy vết
    public async Task<InvoiceIssuerDocumentDto> RemoveAsync(int documentId, CancellationToken ct = default)
    {
        var document = await db.Set<InvoiceIssuerDocument>().SingleOrDefaultAsync(x => x.Id == documentId, ct)
                       ?? throw new NotFoundException("Không tìm thấy chứng từ.");
        if (document.RemovedAt != null)
            return ToDto(document);
        if (await db.Set<InvoiceIssuerProfile>().AnyAsync(x => x.Id == document.ProfileId && x.RegimeConfirmedAt != null, ct))
            throw new ConflictException("Hồ sơ đã duyệt: chứng từ là bằng chứng của lần duyệt, không gỡ được (thêm chứng từ mới nếu cần).");
        await storage.DeleteAsync(new StoredDocumentRef(document.StoragePublicId, document.StorageResourceType, document.StorageDeliveryType), ct);
        (document.RemovedAt, document.RemovedByUserId) = (Now, currentUser.UserId);
        await db.SaveChangesAsync(ct);
        return ToDto(document);
    }

    private static InvoiceIssuerDocumentDto ToDto(InvoiceIssuerDocument x) => new()
    {
        DocumentId = x.Id, ProfileId = x.ProfileId, Kind = x.Kind, FileName = x.FileName, ContentType = x.ContentType, SizeBytes = x.SizeBytes,
        Note = x.Note, UploadedByUserId = x.UploadedByUserId, UploadedAt = x.UploadedAt, RemovedAt = x.RemovedAt
    };
}

[ApiController]
[Authorize(Roles = "Admin," + InvoiceSeriesRules.AccountantRole)]
public class InvoiceIssuerDocumentController(IInvoiceIssuerDocumentService documents) : ControllerBase
{
    [HttpGet("api/admin/invoice-issuers/{profileId:int}/documents")]
    [ProducesResponseType<List<InvoiceIssuerDocumentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(int profileId, CancellationToken ct) => Ok(await documents.GetAsync(profileId, ct));

    [HttpPost("api/admin/invoice-issuers/{profileId:int}/documents")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    [ProducesResponseType<InvoiceIssuerDocumentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Upload(int profileId, [FromForm] InvoiceIssuerDocumentUploadDto dto, CancellationToken ct) =>
        Ok(await documents.UploadAsync(profileId, dto, ct));

    [HttpGet("api/admin/invoice-issuer-documents/{documentId:int}/download-link")]
    [ProducesResponseType<DocumentDownloadLinkDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Link(int documentId, CancellationToken ct) => Ok(await documents.CreateDownloadLinkAsync(documentId, ct));

    [HttpDelete("api/admin/invoice-issuer-documents/{documentId:int}")]
    [ProducesResponseType<InvoiceIssuerDocumentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Remove(int documentId, CancellationToken ct) => Ok(await documents.RemoveAsync(documentId, ct));
}
