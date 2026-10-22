using System.Net.Mail;
using Microsoft.EntityFrameworkCore;

// P5: gửi PO cho đối tác qua email (thân HTML + PDF đính kèm) + trang in / tải PDF. Không cần đối tác có hệ thống (design §3 phương án B);
// đối tác xác nhận ngoài hệ thống. Mỗi lần gửi có 1 dòng nhật ký (ai, tới đâu, bản PO nào, kết quả).
public partial class PurchaseOrderService
{
    public async Task<string> RenderDocumentAsync(int id, CancellationToken cancellationToken = default) =>
        PurchaseOrderDocument.RenderHtml(await PrintModelAsync(await LoadAsync(id, tracked: false, cancellationToken), cancellationToken));

    public async Task<(string FileName, byte[] Content)> RenderPdfAsync(int id, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: false, cancellationToken);
        return (PurchaseOrderDocument.PdfFileName(po), PurchaseOrderPdf.Render(await PrintModelAsync(po, cancellationToken)));
    }

    public async Task<PurchaseOrderDispatchDto> SendToPartnerAsync(int id, SendPurchaseOrderDto dto, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: false, cancellationToken);
        var key = string.IsNullOrWhiteSpace(dto.IdempotencyKey) ? null : dto.IdempotencyKey.Trim();
        if (key != null && await FindDispatchAsync(po.Id, key, cancellationToken) is { } existing)
            return existing;

        if (po.Status is not (PurchaseOrderStatus.Issued or PurchaseOrderStatus.PartiallyReceived))
            throw new BadRequestException(po.Status == PurchaseOrderStatus.Draft
                ? "Chốt PO (issue) trước khi gửi cho đối tác."
                : "Chỉ gửi PO đang chờ nhận hàng.");

        var to = string.IsNullOrWhiteSpace(dto.To) ? po.Partner.Email : dto.To.Trim();
        if (string.IsNullOrWhiteSpace(to))
            throw new BadRequestException("Đối tác chưa có email; nhập địa chỉ nhận.");
        if (!MailAddress.TryCreate(to, out var address) || address.Address != to)
            throw new BadRequestException($"Email '{to}' không hợp lệ.");

        var subject = PurchaseOrderDocument.Subject(po, storeProfile.Value.Name);
        var model = await PrintModelAsync(po, cancellationToken);
        var body = PurchaseOrderDocument.RenderHtml(model, dto.Message);
        // Cùng nội dung với thân email; tạo trước khi claim → lỗi vẽ PDF không để lại dòng Sending
        var pdf = new EmailAttachment(PurchaseOrderDocument.PdfFileName(po), "application/pdf", PurchaseOrderPdf.Render(model));

        // ⚙️ Claim trước khi gửi: dòng Sending (unique theo khóa) → 2 request cùng khóa chỉ 1 bên gửi email
        var dispatch = new PurchaseOrderDispatch
        {
            PurchaseOrderId = po.Id,
            To = to,
            Subject = subject,
            PurchaseOrderVersion = po.Version,
            Status = PurchaseOrderDispatchStatus.Sending,
            IdempotencyKey = key,
            SentByUserId = currentUser.UserId,
            CreatedAt = Now
        };
        db.Set<PurchaseOrderDispatch>().Add(dispatch);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (key != null)
        {
            db.Entry(dispatch).State = EntityState.Detached;
            return await FindDispatchAsync(po.Id, key, cancellationToken)
                ?? throw new ConflictException("PO đang được gửi, thử lại sau.");
        }

        try
        {
            await emailSender.SendAsync(to, subject, body, [pdf], cancellationToken);
            dispatch.Status = PurchaseOrderDispatchStatus.Sent;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Lỗi nhà cung cấp email: ghi lại để Admin thấy và gửi lại (khóa mới), không ném 500
            logger.LogWarning(ex, "Gửi PO {Code} tới đối tác thất bại", po.Code);
            dispatch.Status = PurchaseOrderDispatchStatus.Failed;
            dispatch.Error = ex.Message.Length <= 500 ? ex.Message : ex.Message[..500];
        }
        dispatch.CompletedAt = Now;
        await db.SaveChangesAsync(CancellationToken.None);
        return ToDto(dispatch);
    }

    public async Task<List<PurchaseOrderDispatchDto>> ListDispatchesAsync(int id, CancellationToken cancellationToken = default)
    {
        if (!await db.Set<PurchaseOrder>().AnyAsync(x => x.Id == id, cancellationToken))
            throw new NotFoundException("Không tìm thấy PO.");
        return (await db.Set<PurchaseOrderDispatch>().AsNoTracking().Where(x => x.PurchaseOrderId == id)
                .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ToListAsync(cancellationToken))
            .Select(ToDto).ToList();
    }

    private async Task<PurchaseOrderDispatchDto?> FindDispatchAsync(int poId, string key, CancellationToken cancellationToken) =>
        await db.Set<PurchaseOrderDispatch>().AsNoTracking().Where(x => x.PurchaseOrderId == poId && x.IdempotencyKey == key)
            .Select(x => ToDto(x)).FirstOrDefaultAsync(cancellationToken);

    private async Task<PurchaseOrderPrintModel> PrintModelAsync(PurchaseOrder po, CancellationToken cancellationToken) =>
        PurchaseOrderDocument.BuildModel(po,
            await db.Set<Warehouse>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == po.WarehouseId, cancellationToken),
            storeProfile.Value);

    private static PurchaseOrderDispatchDto ToDto(PurchaseOrderDispatch x) => new()
    {
        DispatchId = x.Id,
        PurchaseOrderId = x.PurchaseOrderId,
        To = x.To,
        Subject = x.Subject,
        PurchaseOrderVersion = x.PurchaseOrderVersion,
        Status = x.Status,
        Error = x.Error,
        SentByUserId = x.SentByUserId,
        CreatedAt = x.CreatedAt,
        CompletedAt = x.CompletedAt
    };
}
