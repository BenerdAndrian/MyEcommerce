using System.Text.Json;
using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

public class SalesInvoiceAdjustmentDto
{
    public int AdjustmentId { get; set; }
    public int SalesInvoiceId { get; set; }
    public SalesInvoiceAdjustmentKind Kind { get; set; }
    public int? RefundId { get; set; }
    public string Reference { get; set; } = "";
    public string Reason { get; set; } = "";
    public SalesInvoiceAdjustmentStatus Status { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal AmountBeforeTax { get; set; }
    public decimal TaxAmount { get; set; }
    public List<SalesInvoiceLine> Lines { get; set; } = [];
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public string? InvoiceNo { get; set; }
    public DateTime? IssuedAt { get; set; }
    public DateTime? ManualRequiredAt { get; set; }
    public int ReminderCount { get; set; }
    public DateTime? ManualResolvedAt { get; set; }
    public string? ManualNote { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class RequestReplacementDto
{
    public string Reason { get; set; } = "";
    // Người mua đã sửa (bỏ trống = giữ của hóa đơn gốc)
    public InvoiceBuyerDto? Buyer { get; set; }
}

public class ResolveAdjustmentDto
{
    // Số hóa đơn điều chỉnh / thay thế kế toán đã lập trên cổng nhà cung cấp
    public string InvoiceNo { get; set; } = "";
    public string? Note { get; set; }
}

// E5: điều chỉnh (theo khoản hoàn) / thay thế (kế toán yêu cầu) lập tự động qua adapter; thất bại hẳn → xử lý tay có theo dõi:
// ManualRequired + thông báo, nhắc lại mỗi Invoices.ManualAdjustmentReminderHours, kế toán ghi số hóa đơn để đóng việc.
public interface ISalesInvoiceAdjustmentService
{
    // Khoản hoàn đã hoàn tất → điều chỉnh giảm (một lần / khoản hoàn); chờ hóa đơn gốc phát hành nếu chưa
    Task RecordRefundAsync(int refundId, CancellationToken ct = default);
    Task<SalesInvoiceAdjustmentDto> RequestReplacementAsync(int invoiceId, RequestReplacementDto dto, CancellationToken ct = default);
    // Phát hành điều chỉnh tới hạn + nhắc việc làm tay; trả số điều chỉnh phát hành được
    Task<int> ProcessDueAsync(CancellationToken ct = default);
    Task<SalesInvoiceAdjustmentDto> RetryAsync(int adjustmentId, CancellationToken ct = default);
    Task<SalesInvoiceAdjustmentDto> ResolveManuallyAsync(int adjustmentId, ResolveAdjustmentDto dto, CancellationToken ct = default);
    Task<List<SalesInvoiceAdjustmentDto>> GetAsync(int? invoiceId, bool manualOnly, CancellationToken ct = default);
}

public class SalesInvoiceAdjustmentService(
    StoreDbContext db,
    EInvoiceProviderSelector providers,
    IInvoiceIssuerProfileService issuers,
    IBusinessSettingsService settings,
    IDomainEventOutbox outbox,
    ICurrentUserService currentUser,
    IOptions<EInvoiceOptions> options,
    TimeProvider timeProvider,
    ILogger<SalesInvoiceAdjustmentService> logger) : ISalesInvoiceAdjustmentService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task RecordRefundAsync(int refundId, CancellationToken ct = default)
    {
        var refund = await db.Set<PaymentRefund>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == refundId, ct);
        if (refund is not { Status: PaymentRefundStatus.Completed })
            return;
        // Chưa có hóa đơn: hóa đơn gốc lập sau sẽ theo số tiền lúc đó; hóa đơn đã hủy: không điều chỉnh
        var invoice = await db.Set<SalesInvoice>().AsNoTracking().FirstOrDefaultAsync(x => x.OrderId == refund.OrderId, ct);
        if (invoice == null || invoice.Status == SalesInvoiceStatus.Cancelled)
            return;
        if (await db.Set<SalesInvoiceAdjustment>().AnyAsync(x => x.SalesInvoiceId == invoice.Id && x.RefundId == refundId, ct))
            return;

        var item = refund.OrderItemId is { } itemId
            ? await db.Set<es.OrderItem>().AsNoTracking().Include(x => x.ProductVariants).ThenInclude(x => x.Product).FirstOrDefaultAsync(x => x.Id == itemId, ct)
            : null;
        var decimals = CurrencyPrecision.GetDecimals(invoice.Currency);
        var fallback = TaxRate.Default(invoice.VatRatePercent ?? await settings.GetIntAsync(BusinessSettingKeys.InvoiceVatRatePercent, ct));
        var lines = SalesInvoiceAdjustmentRules.RefundLines(
            Lines(invoice), item == null ? null : OrderItemSnapshot.ProductName(item), item == null ? null : OrderItemSnapshot.Sku(item),
            refund.RefundedQuantity, refund.ProductAmount, refund.ShippingAmount, refund.OtherAmount, fallback, decimals);
        if (lines.Count == 0)
            return;

        var adjustment = New(invoice, SalesInvoiceAdjustmentKind.Adjustment, SalesInvoiceAdjustmentRules.RefundReference(invoice.Reference, refundId),
            $"Hoàn tiền #{refundId} sau khi phát hành hóa đơn", lines);
        adjustment.RefundId = refundId;
        db.Add(adjustment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();   // ⚙️ sự kiện tới 2 lần song song: unique (hóa đơn, khoản hoàn) giữ một điều chỉnh
        }
    }

    public async Task<SalesInvoiceAdjustmentDto> RequestReplacementAsync(int invoiceId, RequestReplacementDto dto, CancellationToken ct = default)
    {
        var reason = Note(dto.Reason, required: true, "Lý do thay thế")!;
        var invoice = await db.Set<SalesInvoice>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == invoiceId, ct)
            ?? throw new NotFoundException("Không tìm thấy hóa đơn.");
        if (invoice.Status != SalesInvoiceStatus.Issued)
            throw new BadRequestException("Chỉ thay thế hóa đơn đã phát hành (chưa phát hành thì sửa trực tiếp).");
        var replacements = await db.Set<SalesInvoiceAdjustment>().AsNoTracking()
            .Where(x => x.SalesInvoiceId == invoiceId && x.Kind == SalesInvoiceAdjustmentKind.Replacement).ToListAsync(ct);
        if (replacements.Any(x => x.Status is not (SalesInvoiceAdjustmentStatus.Issued or SalesInvoiceAdjustmentStatus.ManualDone)))
            throw new ConflictException("Hóa đơn đang có yêu cầu thay thế chưa xong.");

        var adjustment = New(invoice, SalesInvoiceAdjustmentKind.Replacement,
            SalesInvoiceAdjustmentRules.ReplacementReference(invoice.Reference, replacements.Count + 1), reason, Lines(invoice).ToList());
        if (dto.Buyer != null)
        {
            var buyer = InvoiceBuyerRules.Normalize(dto.Buyer);
            (adjustment.BuyerType, adjustment.BuyerName, adjustment.BuyerTaxCode, adjustment.BuyerAddress, adjustment.BuyerEmail) =
                (buyer.BuyerType, buyer.Name ?? invoice.BuyerName, buyer.TaxCode, buyer.Address, buyer.Email);
        }
        db.Add(adjustment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            throw new ConflictException("Yêu cầu thay thế vừa được tạo ở nơi khác.");
        }
        await TryIssueAsync(adjustment.Id, ct);
        return await GetOneAsync(adjustment.Id, ct);
    }

    public async Task<int> ProcessDueAsync(CancellationToken ct = default)
    {
        var now = Now;
        var ids = await (
                from a in db.Set<SalesInvoiceAdjustment>().AsNoTracking()
                join i in db.Set<SalesInvoice>() on a.SalesInvoiceId equals i.Id
                where i.Status == SalesInvoiceStatus.Issued &&
                      (((a.Status == SalesInvoiceAdjustmentStatus.Pending || a.Status == SalesInvoiceAdjustmentStatus.Failed) &&
                        (a.NextAttemptAt == null || a.NextAttemptAt <= now)) ||
                       (a.Status == SalesInvoiceAdjustmentStatus.Issuing && a.LockedUntil < now))
                orderby a.Id
                select a.Id)
            .Take(Math.Clamp(options.Value.BatchSize, 1, 200))
            .ToListAsync(ct);

        var issued = 0;
        foreach (var id in ids)
            if (await TryIssueAsync(id, ct))
                issued++;
        await RemindAsync(now, ct);
        return issued;
    }

    public async Task<SalesInvoiceAdjustmentDto> RetryAsync(int adjustmentId, CancellationToken ct = default)
    {
        var adjustment = await db.Set<SalesInvoiceAdjustment>().FirstOrDefaultAsync(x => x.Id == adjustmentId, ct) ?? throw NotFound();
        if (adjustment.Status is not (SalesInvoiceAdjustmentStatus.ManualRequired or SalesInvoiceAdjustmentStatus.Failed))
            throw new BadRequestException("Chỉ thử lại điều chỉnh đang lỗi / chờ làm tay.");
        (adjustment.Status, adjustment.Attempts, adjustment.NextAttemptAt, adjustment.ManualRequiredAt, adjustment.UpdatedAt) =
            (SalesInvoiceAdjustmentStatus.Pending, 0, null, null, Now);
        await db.SaveChangesAsync(ct);
        await RefreshInvoiceFlagAsync(adjustment.SalesInvoiceId, ct);
        await TryIssueAsync(adjustmentId, ct);
        return await GetOneAsync(adjustmentId, ct);
    }

    public async Task<SalesInvoiceAdjustmentDto> ResolveManuallyAsync(int adjustmentId, ResolveAdjustmentDto dto, CancellationToken ct = default)
    {
        var number = Note(dto.InvoiceNo, required: true, "Số hóa đơn đã lập")!;
        if (number.Length > 50)
            throw new BadRequestException("Số hóa đơn tối đa 50 ký tự.");
        var note = Note(dto.Note, required: false, "Ghi chú");
        // ⚙️ Chuyển trạng thái có điều kiện: hai người cùng ghi → bên sau 409
        var resolved = await db.Set<SalesInvoiceAdjustment>()
            .Where(x => x.Id == adjustmentId && x.Status == SalesInvoiceAdjustmentStatus.ManualRequired)
            .ExecuteUpdateAsync(x => x
                .SetProperty(a => a.Status, SalesInvoiceAdjustmentStatus.ManualDone)
                .SetProperty(a => a.InvoiceNo, number)
                .SetProperty(a => a.ManualNote, note)
                .SetProperty(a => a.ManualResolvedAt, Now)
                .SetProperty(a => a.ManualResolvedByUserId, currentUser.UserId)
                .SetProperty(a => a.UpdatedAt, Now), ct);
        if (resolved == 0)
            throw new ConflictException("Điều chỉnh không ở trạng thái chờ làm tay.");
        var adjustment = await db.Set<SalesInvoiceAdjustment>().AsNoTracking().SingleAsync(x => x.Id == adjustmentId, ct);
        if (adjustment.Kind == SalesInvoiceAdjustmentKind.Replacement)
            await MarkReplacedAsync(adjustment.SalesInvoiceId, number, ct);
        await RefreshInvoiceFlagAsync(adjustment.SalesInvoiceId, ct);
        return ToDto(adjustment);
    }

    public async Task<List<SalesInvoiceAdjustmentDto>> GetAsync(int? invoiceId, bool manualOnly, CancellationToken ct = default) =>
        (await db.Set<SalesInvoiceAdjustment>().AsNoTracking()
            .Where(x => invoiceId == null || x.SalesInvoiceId == invoiceId)
            .Where(x => !manualOnly || x.Status == SalesInvoiceAdjustmentStatus.ManualRequired)
            .OrderByDescending(x => x.Id).Take(200).ToListAsync(ct))
        .Select(ToDto).ToList();

    // ⚙️ Claim có điều kiện (như phát hành hóa đơn gốc): một worker / request giữ điều chỉnh
    private async Task<bool> TryIssueAsync(int id, CancellationToken ct)
    {
        var now = Now;
        var lockUntil = now.AddMinutes(Math.Clamp(options.Value.LockMinutes, 1, 60));
        var parentIssued = db.Set<SalesInvoice>().Where(i => i.Status == SalesInvoiceStatus.Issued).Select(i => i.Id);
        var claimed = await db.Set<SalesInvoiceAdjustment>()
            .Where(x => x.Id == id && parentIssued.Contains(x.SalesInvoiceId) &&
                        ((x.Status == SalesInvoiceAdjustmentStatus.Pending || x.Status == SalesInvoiceAdjustmentStatus.Failed) && (x.NextAttemptAt == null || x.NextAttemptAt <= now)
                         || x.Status == SalesInvoiceAdjustmentStatus.Issuing && x.LockedUntil < now))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, SalesInvoiceAdjustmentStatus.Issuing)
                .SetProperty(x => x.LockedUntil, lockUntil)
                .SetProperty(x => x.Attempts, x => x.Attempts + 1), ct) == 1;
        if (!claimed)
            return false;

        var adjustment = await db.Set<SalesInvoiceAdjustment>().AsTracking().FirstAsync(x => x.Id == id, ct);
        await db.Entry(adjustment).ReloadAsync(ct);
        var invoice = await db.Set<SalesInvoice>().AsNoTracking().FirstAsync(x => x.Id == adjustment.SalesInvoiceId, ct);
        // Điều chỉnh đi qua đúng nhà cung cấp đã phát hành hóa đơn gốc
        var provider = providers.For(invoice.ProviderCode);
        try
        {
            if (provider == null || !provider.SupportsAdjustments)
                throw new EInvoiceRejectedException(provider == null
                    ? $"Nhà cung cấp {invoice.ProviderCode} của hóa đơn gốc không còn được cấu hình."
                    : $"Nhà cung cấp {provider.Code} chưa hỗ trợ hóa đơn điều chỉnh qua API.");
            var issuer = await issuers.ResolveAsync(await db.Set<es.Order>().Where(x => x.Id == invoice.OrderId).Select(x => x.StoreId).FirstAsync(ct), ct);
            var result = adjustment.Attempts > 1 ? await provider.FindAdjustmentByReferenceAsync(adjustment.Reference, ct) : null;
            result ??= await provider.AdjustAsync(ToRequest(adjustment, invoice, issuer), ct);

            adjustment.Status = SalesInvoiceAdjustmentStatus.Issued;
            (adjustment.ProviderCode, adjustment.InvoiceNo, adjustment.Series, adjustment.LookupCode, adjustment.IssuedAt) =
                (provider.Code, result.InvoiceNo, result.Series, result.LookupCode, result.IssuedAt);
            (adjustment.LastError, adjustment.NextAttemptAt) = (null, null);
        }
        // ⚙️ Như SalesInvoiceService.TryIssueAsync: timeout HttpClient (token chưa hủy) = lỗi tạm thời, chỉ tắt ứng dụng thật mới thoát
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Hóa đơn điều chỉnh {AdjustmentId} thất bại (lần {Attempt})", adjustment.Id, adjustment.Attempts);
            adjustment.LastError = ex.Message.Length <= 500 ? ex.Message : ex.Message[..500];
            if (SalesInvoiceAdjustmentRules.GoesManual(ex is EInvoiceRejectedException, adjustment.Attempts, options.Value.MaxAttempts,
                    provider?.SupportsAdjustments == true))
            {
                adjustment.Status = SalesInvoiceAdjustmentStatus.ManualRequired;
                adjustment.ManualRequiredAt = Now;
                outbox.Add(new SalesInvoiceAdjustmentRequired(invoice.Id, invoice.OrderId, adjustment.Id, adjustment.LastError, 0));
            }
            else
            {
                adjustment.Status = SalesInvoiceAdjustmentStatus.Failed;
                adjustment.NextAttemptAt = SalesInvoiceRules.NextAttempt(Now, adjustment.Attempts);
            }
        }

        adjustment.LockedUntil = null;
        adjustment.UpdatedAt = Now;
        await db.SaveChangesAsync(CancellationToken.None);
        if (adjustment.Status == SalesInvoiceAdjustmentStatus.Issued && adjustment.Kind == SalesInvoiceAdjustmentKind.Replacement)
            await MarkReplacedAsync(invoice.Id, adjustment.InvoiceNo!, CancellationToken.None);
        await RefreshInvoiceFlagAsync(invoice.Id, CancellationToken.None);
        return adjustment.Status == SalesInvoiceAdjustmentStatus.Issued;
    }

    // Nhắc lại việc làm tay quá hạn (mỗi N giờ); ⚙️ claim theo LastRemindedAt đã đọc → nhiều worker không nhắc trùng
    private async Task RemindAsync(DateTime now, CancellationToken ct)
    {
        var hours = await settings.GetIntAsync(BusinessSettingKeys.InvoiceManualAdjustmentReminderHours, ct);
        if (hours <= 0)
            return;
        var candidates = await db.Set<SalesInvoiceAdjustment>().AsNoTracking()
            .Where(x => x.Status == SalesInvoiceAdjustmentStatus.ManualRequired).OrderBy(x => x.Id).Take(200).ToListAsync(ct);
        foreach (var due in candidates.Where(x => SalesInvoiceAdjustmentRules.ReminderDue(x, now, hours)))
        {
            var claimed = await db.Set<SalesInvoiceAdjustment>()
                .Where(x => x.Id == due.Id && x.Status == SalesInvoiceAdjustmentStatus.ManualRequired && x.LastRemindedAt == due.LastRemindedAt)
                .ExecuteUpdateAsync(x => x.SetProperty(a => a.LastRemindedAt, now).SetProperty(a => a.ReminderCount, a => a.ReminderCount + 1), ct);
            if (claimed == 0)
                continue;
            var orderId = await db.Set<SalesInvoice>().Where(x => x.Id == due.SalesInvoiceId).Select(x => x.OrderId).FirstAsync(ct);
            outbox.Add(new SalesInvoiceAdjustmentRequired(due.SalesInvoiceId, orderId, due.Id, due.LastError ?? due.Reason, due.ReminderCount + 1));
            await db.SaveChangesAsync(ct);
        }
    }

    // Hóa đơn gốc bị thay thế: không còn hiệu lực (đánh dấu hủy kèm số hóa đơn thay thế)
    private Task MarkReplacedAsync(int invoiceId, string replacementNo, CancellationToken ct) =>
        db.Set<SalesInvoice>().Where(x => x.Id == invoiceId && x.Status == SalesInvoiceStatus.Issued)
            .ExecuteUpdateAsync(x => x
                .SetProperty(i => i.Status, SalesInvoiceStatus.Cancelled)
                .SetProperty(i => i.CancelledAt, Now)
                .SetProperty(i => i.CancelReason, $"Bị thay thế bởi hóa đơn {replacementNo}")
                .SetProperty(i => i.Version, i => i.Version + 1), ct);

    // SalesInvoice.AdjustmentRequiredAt = còn điều chỉnh phải làm tay (danh sách "cần xử lý" của kế toán)
    private async Task RefreshInvoiceFlagAsync(int invoiceId, CancellationToken ct)
    {
        var manual = await db.Set<SalesInvoiceAdjustment>().AsNoTracking()
            .Where(x => x.SalesInvoiceId == invoiceId && x.Status == SalesInvoiceAdjustmentStatus.ManualRequired)
            .MinAsync(x => x.ManualRequiredAt, ct);
        await db.Set<SalesInvoice>().Where(x => x.Id == invoiceId)
            .ExecuteUpdateAsync(x => x.SetProperty(i => i.AdjustmentRequiredAt, manual), ct);
    }

    private SalesInvoiceAdjustment New(SalesInvoice invoice, SalesInvoiceAdjustmentKind kind, string reference, string reason, List<SalesInvoiceLine> lines)
    {
        var totals = SalesInvoiceRules.Totals(lines);
        return new SalesInvoiceAdjustment
        {
            SalesInvoiceId = invoice.Id, Kind = kind, Reference = reference, Reason = reason, Status = SalesInvoiceAdjustmentStatus.Pending,
            TotalAmount = totals.Total, AmountBeforeTax = totals.BeforeTax, TaxAmount = totals.Tax, LinesJson = JsonSerializer.Serialize(lines),
            BuyerType = invoice.BuyerType, BuyerName = invoice.BuyerName, BuyerTaxCode = invoice.BuyerTaxCode,
            BuyerAddress = invoice.BuyerAddress, BuyerEmail = invoice.BuyerEmail,
            CreatedAt = Now, UpdatedAt = Now
        };
    }

    private static List<SalesInvoiceLine> Lines(SalesInvoice invoice) => JsonSerializer.Deserialize<List<SalesInvoiceLine>>(invoice.LinesJson) ?? [];

    private static EInvoiceAdjustRequest ToRequest(SalesInvoiceAdjustment a, SalesInvoice original, ResolvedIssuer issuer) => new(
        a.Reference, a.Kind, original.InvoiceNo!, original.Series, original.IssuedAt, a.Reason, original.Currency,
        a.TotalAmount, a.AmountBeforeTax, a.TaxAmount, a.BuyerType, a.BuyerName, a.BuyerEmail, a.BuyerAddress, a.BuyerTaxCode,
        JsonSerializer.Deserialize<List<SalesInvoiceLine>>(a.LinesJson) ?? [], issuer.SellerName, issuer.SellerTaxCode, issuer.SellerAddress);

    private async Task<SalesInvoiceAdjustmentDto> GetOneAsync(int id, CancellationToken ct) =>
        ToDto(await db.Set<SalesInvoiceAdjustment>().AsNoTracking().SingleAsync(x => x.Id == id, ct));

    private static string? Note(string? value, bool required, string field)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return required ? throw new BadRequestException($"{field} là bắt buộc.") : null;
        return trimmed.Length > 500 ? throw new BadRequestException($"{field} tối đa 500 ký tự.") : trimmed;
    }

    private static NotFoundException NotFound() => new("Không tìm thấy hóa đơn điều chỉnh.");

    private static SalesInvoiceAdjustmentDto ToDto(SalesInvoiceAdjustment x) => new()
    {
        AdjustmentId = x.Id, SalesInvoiceId = x.SalesInvoiceId, Kind = x.Kind, RefundId = x.RefundId, Reference = x.Reference, Reason = x.Reason,
        Status = x.Status, TotalAmount = x.TotalAmount, AmountBeforeTax = x.AmountBeforeTax, TaxAmount = x.TaxAmount,
        Lines = JsonSerializer.Deserialize<List<SalesInvoiceLine>>(x.LinesJson) ?? [], Attempts = x.Attempts, LastError = x.LastError,
        InvoiceNo = x.InvoiceNo, IssuedAt = x.IssuedAt, ManualRequiredAt = x.ManualRequiredAt, ReminderCount = x.ReminderCount,
        ManualResolvedAt = x.ManualResolvedAt, ManualNote = x.ManualNote, CreatedAt = x.CreatedAt
    };
}

// Kế toán (Admin): theo dõi điều chỉnh / thay thế, yêu cầu thay thế, thử lại, ghi kết quả làm tay
[ApiController]
[Route("api/admin/sales-invoices")]
// s15v E6c: kế toán (Accountant) cùng Admin xử lý hóa đơn
[Authorize(Roles = "Admin," + InvoiceSeriesRules.AccountantRole)]
public class SalesInvoiceAdjustmentsController(ISalesInvoiceAdjustmentService adjustments) : ControllerBase
{
    [HttpGet("adjustments")]
    [ProducesResponseType<List<SalesInvoiceAdjustmentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromQuery] int? invoiceId, [FromQuery] bool manualOnly = false, CancellationToken ct = default) =>
        Ok(await adjustments.GetAsync(invoiceId, manualOnly, ct));

    [HttpPost("{id:int}/replace")]
    [ProducesResponseType<SalesInvoiceAdjustmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Replace(int id, RequestReplacementDto dto, CancellationToken ct) => Ok(await adjustments.RequestReplacementAsync(id, dto, ct));

    [HttpPost("adjustments/{id:int}/retry")]
    [ProducesResponseType<SalesInvoiceAdjustmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Retry(int id, CancellationToken ct) => Ok(await adjustments.RetryAsync(id, ct));

    [HttpPost("adjustments/{id:int}/resolve")]
    [ProducesResponseType<SalesInvoiceAdjustmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Resolve(int id, ResolveAdjustmentDto dto, CancellationToken ct) => Ok(await adjustments.ResolveManuallyAsync(id, dto, ct));
}
