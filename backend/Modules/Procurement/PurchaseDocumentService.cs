using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

// P3b: chứng từ mua hàng (hợp đồng, hóa đơn đầu vào, phiếu giao, biên bản QC) gắn đối tác / PO — chỉ Admin
// (giá mua là bí mật kinh doanh). File nằm trên kho riêng tư (IPrivateDocumentStorage), không có URL công khai;
// Admin xin link tải ký có hạn mỗi lần cần xem.
public interface IPurchaseDocumentService
{
    Task<PagedResult<PurchaseDocumentDto>> QueryAsync(PurchaseDocumentQueryDto query, CancellationToken cancellationToken = default);
    Task<PurchaseDocumentDto> GetAsync(int id, CancellationToken cancellationToken = default);
    Task<PurchaseDocumentDto> UploadAsync(PurchaseDocumentUploadDto dto, CancellationToken cancellationToken = default);
    Task<PurchaseDocumentDto> UpdateAsync(int id, PurchaseDocumentInfoDto dto, CancellationToken cancellationToken = default);
    Task<DocumentDownloadLinkDto> CreateDownloadLinkAsync(int id, CancellationToken cancellationToken = default);
    Task<PurchaseDocumentDto> VoidAsync(int id, string reason, CancellationToken cancellationToken = default);
    Task<PurchaseDocumentDto> DeleteFileAsync(int id, CancellationToken cancellationToken = default);
}

public class PurchaseDocumentService(
    StoreDbContext db,
    IPrivateDocumentStorage storage,
    ICurrentUserService currentUser,
    IOptions<PurchaseDocumentOptions> options,
    IOptions<StoreCurrencyOptions> currency,
    TimeProvider timeProvider,
    ILogger<PurchaseDocumentService> logger) : IPurchaseDocumentService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<PagedResult<PurchaseDocumentDto>> QueryAsync(PurchaseDocumentQueryDto query, CancellationToken cancellationToken = default)
    {
        var (page, size) = ProcurementPaging.Normalize(query.CurrentPage, query.PageSize);
        var q = Documents();
        if (query.PartnerId is { } partnerId) q = q.Where(x => x.PartnerId == partnerId);
        if (query.PurchaseOrderId is { } poId) q = q.Where(x => x.PurchaseOrderId == poId);
        if (query.Kind is { } kind) q = q.Where(x => x.Kind == kind);
        if (!query.IncludeVoided) q = q.Where(x => x.VoidedAt == null);

        var total = await q.CountAsync(cancellationToken);
        var items = await q.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        return ProcurementPaging.Page(items.Select(ToDto).ToList(), total, page, size);
    }

    public async Task<PurchaseDocumentDto> GetAsync(int id, CancellationToken cancellationToken = default) =>
        ToDto(await Documents().FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw NotFound());

    public async Task<PurchaseDocumentDto> UploadAsync(PurchaseDocumentUploadDto dto, CancellationToken cancellationToken = default)
    {
        var file = dto.File ?? throw new BadRequestException("Cần chọn file chứng từ.");

        // Kiểm hết (loại file, đối tác, PO, trùng số) TRƯỚC khi tải lên → lỗi nghiệp vụ không để lại file mồ côi trên kho
        var header = new byte[PurchaseDocumentRules.HeaderBytes];
        int read;
        await using (var peek = file.OpenReadStream())
            read = await peek.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        var format = PurchaseDocumentRules.ValidateFile(file.FileName, file.ContentType, file.Length, header.AsSpan(0, read), options.Value.MaxFileSizeBytes);

        var document = new PurchaseDocument
        {
            FileName = PurchaseDocumentRules.SafeFileName(file.FileName),
            ContentType = file.ContentType.Trim().ToLowerInvariant(),
            SizeBytes = file.Length,
            UploadedByUserId = currentUser.UserId,
            CreatedAt = Now
        };
        await ApplyInfoAsync(document, dto, cancellationToken);

        StoredDocumentRef stored;
        await using (var content = file.OpenReadStream())
            stored = await storage.UploadAsync(content, document.FileName, format, options.Value.Folder, cancellationToken);
        document.StoragePublicId = stored.PublicId;
        document.StorageResourceType = stored.ResourceType;
        document.StorageDeliveryType = stored.DeliveryType;

        db.Set<PurchaseDocument>().Add(document);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Bù trừ: không lưu được bản ghi (vd. trùng số do 2 người nhập cùng lúc) → xóa file vừa tải (best effort)
            try { await storage.DeleteAsync(stored, CancellationToken.None); }
            catch (Exception cleanup) { logger.LogWarning(cleanup, "Không xóa được chứng từ mồ côi {PublicId}", stored.PublicId); }
            throw;
        }

        return await GetAsync(document.Id, cancellationToken);
    }

    // Sửa thông tin (gõ nhầm số, ngày, tiền); file không đổi — sai file thì hủy rồi tải lại
    public async Task<PurchaseDocumentDto> UpdateAsync(int id, PurchaseDocumentInfoDto dto, CancellationToken cancellationToken = default)
    {
        var document = await LoadActiveAsync(id, cancellationToken);
        if (dto.PartnerId is { } partnerId && partnerId != document.PartnerId)
            throw new BadRequestException("Không đổi được đối tác của chứng từ; hủy và tải lại cho đúng đối tác.");

        await ApplyInfoAsync(document, dto, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<DocumentDownloadLinkDto> CreateDownloadLinkAsync(int id, CancellationToken cancellationToken = default)
    {
        var document = await db.Set<PurchaseDocument>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw NotFound();
        if (document.FileDeletedAt != null)
            throw new BadRequestException("File của chứng từ này đã bị xóa khỏi kho.");

        var expiresAt = Now.AddMinutes(Math.Clamp(options.Value.DownloadLinkMinutes, 1, 60));
        var url = storage.CreateDownloadUrl(Ref(document), document.FileName, expiresAt);
        // Dấu vết ai xem chứng từ (log, không lưu link)
        logger.LogInformation("User {UserId} lấy link tải chứng từ {DocumentId}, hết hạn {ExpiresAt:o}", currentUser.UserId, id, expiresAt);
        return new DocumentDownloadLinkDto { Url = url, ExpiresAt = expiresAt };
    }

    public async Task<PurchaseDocumentDto> VoidAsync(int id, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new BadRequestException("Cần nhập lý do.");

        var document = await LoadActiveAsync(id, cancellationToken);
        document.VoidedAt = Now;
        document.VoidedByUserId = currentUser.UserId;
        document.VoidReason = reason.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    // Xóa hẳn file (tải nhầm file nhạy cảm): chỉ sau khi đã hủy; bản ghi + lý do hủy giữ lại để truy vết
    public async Task<PurchaseDocumentDto> DeleteFileAsync(int id, CancellationToken cancellationToken = default)
    {
        var document = await db.Set<PurchaseDocument>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw NotFound();
        if (document.VoidedAt == null)
            throw new BadRequestException("Hủy chứng từ (kèm lý do) trước khi xóa file.");
        if (document.FileDeletedAt != null)
            return await GetAsync(id, cancellationToken);

        // Gọi kho trước, ghi DB sau: kho lỗi → bản ghi chưa đổi, gọi lại được; "không tìm thấy" coi như đã xóa
        await storage.DeleteAsync(Ref(document), cancellationToken);
        document.FileDeletedAt = Now;
        document.FileDeletedByUserId = currentUser.UserId;
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    private async Task ApplyInfoAsync(PurchaseDocument document, PurchaseDocumentInfoDto dto, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(dto.Kind))
            throw new BadRequestException("Loại chứng từ không hợp lệ.");
        if (dto.AmountBeforeTax < 0 || dto.TaxAmount < 0)
            throw new BadRequestException("Số tiền không được âm.");
        if (dto.IssuedAt > Now.AddDays(1))
            throw new BadRequestException("Ngày chứng từ không được ở tương lai.");

        // Đối tác: lấy từ PO nếu có (gửi kèm phải khớp), không thì bắt buộc
        int partnerId;
        string? poCurrency = null;
        if (dto.PurchaseOrderId is { } poId)
        {
            var po = await db.Set<PurchaseOrder>().AsNoTracking().Where(x => x.Id == poId)
                .Select(x => new { x.PartnerId, x.Currency }).FirstOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Không tìm thấy PO.");
            if (dto.PartnerId is { } given && given != po.PartnerId)
                throw new BadRequestException("PO không thuộc đối tác đã chọn.");
            if (document.Id != 0 && po.PartnerId != document.PartnerId)
                throw new BadRequestException("PO không thuộc đối tác của chứng từ.");
            partnerId = po.PartnerId;
            poCurrency = po.Currency;
        }
        else
        {
            partnerId = document.Id != 0 ? document.PartnerId
                : dto.PartnerId ?? throw new BadRequestException("Chọn đối tác hoặc PO cho chứng từ.");
            if (document.Id == 0 && !await db.Set<Partner>().AnyAsync(x => x.Id == partnerId, cancellationToken))
                throw new NotFoundException("Không tìm thấy đối tác.");
        }

        var series = PurchaseDocumentRules.NormalizeSeries(dto.Series);
        var number = PurchaseDocumentRules.NormalizeNumber(dto.Number);
        if (number != null && await db.Set<PurchaseDocument>().AnyAsync(x => x.Id != document.Id && x.PartnerId == partnerId
                && x.Kind == dto.Kind && x.Series == series && x.Number == number && x.VoidedAt == null, cancellationToken))
            throw new ConflictException("Chứng từ cùng loại, ký hiệu và số của đối tác này đã được ghi nhận.");

        var docCurrency = CurrencyPrecision.Normalize(poCurrency ?? currency.Value.BaseCurrency);
        var decimals = CurrencyPrecision.GetDecimals(docCurrency);
        decimal? Round(decimal? value) => value is { } v ? Math.Round(v, decimals, MidpointRounding.AwayFromZero) : null;

        document.PartnerId = partnerId;
        document.PurchaseOrderId = dto.PurchaseOrderId;
        document.Kind = dto.Kind;
        document.Series = series;
        document.Number = number;
        document.IssuedAt = dto.IssuedAt;
        document.AmountBeforeTax = Round(dto.AmountBeforeTax);
        document.TaxAmount = Round(dto.TaxAmount);
        document.Currency = dto.AmountBeforeTax != null || dto.TaxAmount != null ? docCurrency : null;
        document.Note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim();
    }

    private async Task<PurchaseDocument> LoadActiveAsync(int id, CancellationToken cancellationToken)
    {
        var document = await db.Set<PurchaseDocument>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw NotFound();
        if (document.VoidedAt != null)
            throw new BadRequestException("Chứng từ đã bị hủy.");
        return document;
    }

    private IQueryable<PurchaseDocument> Documents() =>
        db.Set<PurchaseDocument>().AsNoTracking().Include(x => x.Partner).Include(x => x.PurchaseOrder);

    private static StoredDocumentRef Ref(PurchaseDocument x) => new(x.StoragePublicId, x.StorageResourceType, x.StorageDeliveryType);

    private static NotFoundException NotFound() => new("Không tìm thấy chứng từ.");

    private static PurchaseDocumentDto ToDto(PurchaseDocument x) => new()
    {
        DocumentId = x.Id,
        PartnerId = x.PartnerId,
        PartnerName = x.Partner.Name,
        PurchaseOrderId = x.PurchaseOrderId,
        PurchaseOrderCode = x.PurchaseOrder?.Code,
        Kind = x.Kind,
        Series = x.Series,
        Number = x.Number,
        IssuedAt = x.IssuedAt,
        Currency = x.Currency,
        AmountBeforeTax = x.AmountBeforeTax,
        TaxAmount = x.TaxAmount,
        Note = x.Note,
        FileName = x.FileName,
        ContentType = x.ContentType,
        SizeBytes = x.SizeBytes,
        UploadedByUserId = x.UploadedByUserId,
        CreatedAt = x.CreatedAt,
        VoidedAt = x.VoidedAt,
        VoidReason = x.VoidReason,
        FileAvailable = x.FileDeletedAt == null
    };
}
