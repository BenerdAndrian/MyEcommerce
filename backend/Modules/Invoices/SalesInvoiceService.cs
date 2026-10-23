using System.Text.Json;
using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

public sealed record SalesInvoiceIssued(int InvoiceId, int OrderId, string InvoiceNo, string LookupCode) : DomainEvent;
public sealed record SalesInvoiceReviewRequired(int InvoiceId, int OrderId, string Reason) : DomainEvent;
public sealed record SalesInvoiceAdjustmentRequired(int InvoiceId, int OrderId, int RefundId) : DomainEvent;

// P6: một nơi tạo + phát hành hóa đơn bán hàng. Tự động: đơn tới thời điểm lập (SalesInvoiceTimingRules) → tạo Pending
// (handler sự kiện) → worker phát hành qua IEInvoiceProvider (retry + backoff, đối soát theo mã tham chiếu).
// Ngoại lệ cho kế toán (Admin): phát hành lại ngay, tạo tay, hủy; danh sách lỗi / cần xem / cần điều chỉnh.
public interface ISalesInvoiceService
{
    Task EnsureForOrderAsync(int orderId, CancellationToken cancellationToken = default);
    Task<int> ProcessDueAsync(CancellationToken cancellationToken = default);
    Task MarkAdjustmentRequiredAsync(int orderId, int refundId, CancellationToken cancellationToken = default);

    Task<PagedResult<SalesInvoiceDto>> QueryAsync(SalesInvoiceQueryDto query, CancellationToken cancellationToken = default);
    Task<SalesInvoiceDto> GetAsync(int id, CancellationToken cancellationToken = default);
    Task<SalesInvoiceDto> CreateForOrderAsync(int orderId, CancellationToken cancellationToken = default);
    Task<SalesInvoiceDto> RetryAsync(int id, CancellationToken cancellationToken = default);
    Task<SalesInvoiceDto> CancelAsync(int id, ReasonInput reason, CancellationToken cancellationToken = default);
    // Kế toán sửa người mua trước khi phát hành (vd. MST bị nhà cung cấp từ chối, khách báo sai)
    Task<SalesInvoiceDto> UpdateBuyerAsync(int id, InvoiceBuyerDto dto, CancellationToken cancellationToken = default);
    Task<CustomerInvoiceDto> GetForMyOrderAsync(int orderId, CancellationToken cancellationToken = default);
}

public class SalesInvoiceService(
    StoreDbContext db,
    IEnumerable<IEInvoiceProvider> providers,
    IOptions<EInvoiceOptions> options,
    IBusinessSettingsService settings,
    IDomainEventOutbox outbox,
    ICurrentUserService currentUser,
    TimeProvider timeProvider,
    ILogger<SalesInvoiceService> logger,
    IReasonTemplateService reasons) : ISalesInvoiceService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    private IEInvoiceProvider? Provider =>
        string.IsNullOrWhiteSpace(options.Value.Provider) ? null
            : providers.FirstOrDefault(x => string.Equals(x.Code, options.Value.Provider, StringComparison.OrdinalIgnoreCase));

    public async Task EnsureForOrderAsync(int orderId, CancellationToken cancellationToken = default)
    {
        if (await db.Set<SalesInvoice>().AnyAsync(x => x.OrderId == orderId, cancellationToken))
            return;
        var order = await LoadOrderAsync(orderId, cancellationToken);
        if (order == null || !SalesInvoiceTimingRules.IsDue(order.OrderFulfillmentStatus))
            return;

        db.Set<SalesInvoice>().Add(await BuildAsync(order, cancellationToken));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Sự kiện tới 2 lần song song: bên kia đã tạo (unique OrderId) → không có gì để làm; lỗi khác → ném lại
            db.ChangeTracker.Clear();
            if (!await db.Set<SalesInvoice>().AsNoTracking().AnyAsync(x => x.OrderId == orderId, CancellationToken.None))
                throw;
        }
    }

    public async Task<int> ProcessDueAsync(CancellationToken cancellationToken = default)
    {
        if (Provider == null)
            return 0;   // chưa có nhà cung cấp: hóa đơn nằm chờ, không quay vòng vô ích

        var now = Now;
        var ids = await db.Set<SalesInvoice>().AsNoTracking()
            .Where(x => x.ReviewRequiredAt == null &&
                        (((x.Status == SalesInvoiceStatus.Pending || x.Status == SalesInvoiceStatus.Failed) && (x.NextAttemptAt == null || x.NextAttemptAt <= now))
                         || (x.Status == SalesInvoiceStatus.Issuing && x.LockedUntil < now)))
            .OrderBy(x => x.NextAttemptAt).ThenBy(x => x.Id)
            .Select(x => x.Id).Take(Math.Clamp(options.Value.BatchSize, 1, 200))
            .ToListAsync(cancellationToken);

        var processed = 0;
        foreach (var id in ids)
            if (await TryIssueAsync(id, cancellationToken))
                processed++;
        return processed;
    }

    public async Task MarkAdjustmentRequiredAsync(int orderId, int refundId, CancellationToken cancellationToken = default)
    {
        var invoice = await db.Set<SalesInvoice>().FirstOrDefaultAsync(x => x.OrderId == orderId, cancellationToken);
        if (invoice is not { Status: SalesInvoiceStatus.Issued })
            return;   // chưa phát hành: hóa đơn gốc sẽ phát hành theo số đã chốt; kế toán thấy hoàn tiền trên đơn
        invoice.AdjustmentRequiredAt ??= Now;
        Touch(invoice);
        outbox.Add(new SalesInvoiceAdjustmentRequired(invoice.Id, orderId, refundId));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<PagedResult<SalesInvoiceDto>> QueryAsync(SalesInvoiceQueryDto query, CancellationToken cancellationToken = default)
    {
        var (page, size) = (Math.Max(query.CurrentPage, 1), query.PageSize is < 1 or > 100 ? 20 : query.PageSize);
        var q = db.Set<SalesInvoice>().AsNoTracking();
        if (query.Status is { } status) q = q.Where(x => x.Status == status);
        if (query.OrderId is { } orderId) q = q.Where(x => x.OrderId == orderId);
        if (query.NeedsAttention == true) q = q.Where(x => x.ReviewRequiredAt != null || x.AdjustmentRequiredAt != null || x.Status == SalesInvoiceStatus.Failed);

        var total = await q.CountAsync(cancellationToken);
        var items = await q.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        return new PagedResult<SalesInvoiceDto>
        {
            Items = items.Select(ToDto).ToList(), TotalItems = total, CurrentPage = page, PageSize = size,
            TotalPages = (int)Math.Ceiling(total / (double)size)
        };
    }

    public async Task<SalesInvoiceDto> GetAsync(int id, CancellationToken cancellationToken = default) =>
        ToDto(await db.Set<SalesInvoice>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw NotFound());

    // Kế toán tạo tay (sự kiện bị sót, đơn cũ trước P6): vẫn theo đúng luật thời điểm
    public async Task<SalesInvoiceDto> CreateForOrderAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var order = await LoadOrderAsync(orderId, cancellationToken) ?? throw new NotFoundException("Không tìm thấy đơn hàng.");
        if (!SalesInvoiceTimingRules.IsDue(order.OrderFulfillmentStatus))
            throw new BadRequestException("Đơn chưa giao thành công: chưa tới thời điểm lập hóa đơn.");
        await EnsureForOrderAsync(orderId, cancellationToken);
        var invoice = await db.Set<SalesInvoice>().AsNoTracking().FirstAsync(x => x.OrderId == orderId, cancellationToken);
        if (invoice.Status is SalesInvoiceStatus.Pending or SalesInvoiceStatus.Failed && Provider != null)
            await TryIssueAsync(invoice.Id, cancellationToken);
        return await GetAsync(invoice.Id, cancellationToken);
    }

    // Kế toán bấm "phát hành lại": bỏ cờ cần xem, thử ngay (vẫn qua claim → không gọi trùng với worker)
    public async Task<SalesInvoiceDto> RetryAsync(int id, CancellationToken cancellationToken = default)
    {
        if (Provider == null)
            throw new BadRequestException("Chưa cấu hình nhà cung cấp hóa đơn điện tử (EInvoice:Provider).");
        var invoice = await db.Set<SalesInvoice>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw NotFound();
        if (invoice.Status is not (SalesInvoiceStatus.Pending or SalesInvoiceStatus.Failed))
            throw new BadRequestException("Chỉ phát hành lại hóa đơn đang chờ hoặc lỗi.");

        invoice.ReviewRequiredAt = null;
        invoice.NextAttemptAt = null;
        Touch(invoice);
        await db.SaveChangesAsync(cancellationToken);
        await TryIssueAsync(id, cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<SalesInvoiceDto> CancelAsync(int id, ReasonInput reason, CancellationToken cancellationToken = default)
    {
        // s15k: mẫu lý do (ReasonPurpose.InvoiceCancel) hoặc tự nhập
        var reasonText = (await reasons.ResolveAsync(ReasonPurpose.InvoiceCancel, reason))!;
        var invoice = await db.Set<SalesInvoice>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw NotFound();
        switch (invoice.Status)
        {
            case SalesInvoiceStatus.Cancelled:
                return ToDto(invoice);
            case SalesInvoiceStatus.Issuing:
                throw new ConflictException("Hóa đơn đang được phát hành, thử lại sau.");
            case SalesInvoiceStatus.Issued:
                // Hủy trên nhà cung cấp trước; lỗi → bản ghi chưa đổi, kế toán thử lại
                var provider = Provider is { } p && string.Equals(p.Code, invoice.ProviderCode, StringComparison.OrdinalIgnoreCase) ? p
                    : throw new BadRequestException($"Nhà cung cấp {invoice.ProviderCode} của hóa đơn không còn được cấu hình.");
                await provider.CancelAsync(invoice.InvoiceNo!, reasonText, cancellationToken);
                break;
        }

        invoice.Status = SalesInvoiceStatus.Cancelled;
        invoice.CancelledAt = Now;
        invoice.CancelledByUserId = currentUser.UserId;
        invoice.CancelReason = reasonText;
        Touch(invoice);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(invoice);
    }

    public async Task<SalesInvoiceDto> UpdateBuyerAsync(int id, InvoiceBuyerDto dto, CancellationToken cancellationToken = default)
    {
        var buyer = InvoiceBuyerRules.Normalize(dto);
        var invoice = await db.Set<SalesInvoice>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw NotFound();
        if (invoice.Status is not (SalesInvoiceStatus.Pending or SalesInvoiceStatus.Failed))
            throw new BadRequestException("Chỉ sửa người mua khi hóa đơn chưa phát hành; đã phát hành thì lập hóa đơn điều chỉnh.");

        var resolved = InvoiceBuyerRules.Resolve(new OrderInvoiceInfo
            { BuyerType = buyer.BuyerType, Name = buyer.Name, TaxCode = buyer.TaxCode, Address = buyer.Address, Email = buyer.Email },
            null, invoice.BuyerName, invoice.BuyerEmail, invoice.BuyerAddress);
        SetBuyer(invoice, resolved);
        Touch(invoice);
        await db.SaveChangesAsync(cancellationToken);   // Version: worker vừa claim → 409, sửa lại sau
        return ToDto(invoice);
    }

    public async Task<CustomerInvoiceDto> GetForMyOrderAsync(int orderId, CancellationToken cancellationToken = default)
    {
        // Phạm vi trong truy vấn: đơn của người khác → 404 như đơn không có
        var invoice = await db.Set<SalesInvoice>().AsNoTracking()
            .Where(x => x.OrderId == orderId && x.Status == SalesInvoiceStatus.Issued &&
                        db.Set<es.Order>().Any(o => o.Id == orderId && o.UserID == currentUser.UserId))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Đơn hàng chưa có hóa đơn điện tử.");
        return new CustomerInvoiceDto
        {
            OrderId = orderId, BuyerType = invoice.BuyerType, BuyerName = invoice.BuyerName, BuyerTaxCode = invoice.BuyerTaxCode,
            InvoiceNo = invoice.InvoiceNo!, Series = invoice.Series, LookupCode = invoice.LookupCode,
            IssuedAt = invoice.IssuedAt, TotalAmount = invoice.TotalAmount, Currency = invoice.Currency
        };
    }

    // ⚙️ Claim bằng UPDATE có điều kiện (chỉ 1 worker / 1 request giữ hóa đơn); dòng Issuing quá hạn khóa được nhặt lại
    private async Task<bool> TryIssueAsync(int id, CancellationToken cancellationToken)
    {
        var provider = Provider;
        if (provider == null)
            return false;

        var now = Now;
        var lockUntil = now.AddMinutes(Math.Clamp(options.Value.LockMinutes, 1, 60));
        var claimed = await db.Set<SalesInvoice>()
            .Where(x => x.Id == id && x.ReviewRequiredAt == null &&
                        ((x.Status == SalesInvoiceStatus.Pending || x.Status == SalesInvoiceStatus.Failed) && (x.NextAttemptAt == null || x.NextAttemptAt <= now)
                         || x.Status == SalesInvoiceStatus.Issuing && x.LockedUntil < now))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, SalesInvoiceStatus.Issuing)
                .SetProperty(x => x.LockedUntil, lockUntil)
                .SetProperty(x => x.Attempts, x => x.Attempts + 1)
                .SetProperty(x => x.Version, x => x.Version + 1), cancellationToken) == 1;
        if (!claimed)
            return false;

        var invoice = await db.Set<SalesInvoice>().AsTracking().FirstAsync(x => x.Id == id, cancellationToken);
        await db.Entry(invoice).ReloadAsync(cancellationToken);
        try
        {
            // Lần thử thứ 2 trở đi: có thể lần trước đã phát hành rồi mới lỗi mạng → tra theo mã tham chiếu trước
            var result = invoice.Attempts > 1 ? await provider.FindByReferenceAsync(invoice.Reference, cancellationToken) : null;
            result ??= await provider.IssueAsync(ToRequest(invoice), cancellationToken);

            invoice.Status = SalesInvoiceStatus.Issued;
            invoice.ProviderCode = provider.Code;
            invoice.InvoiceNo = result.InvoiceNo;
            invoice.Series = result.Series;
            invoice.LookupCode = result.LookupCode;
            invoice.IssuedAt = result.IssuedAt;
            invoice.LastError = null;
            invoice.NextAttemptAt = null;
            outbox.Add(new SalesInvoiceIssued(invoice.Id, invoice.OrderId, result.InvoiceNo, result.LookupCode));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var rejected = ex is EInvoiceRejectedException;
            logger.LogWarning(ex, "Phát hành hóa đơn cho đơn {OrderId} thất bại (lần {Attempt})", invoice.OrderId, invoice.Attempts);
            invoice.Status = SalesInvoiceStatus.Failed;
            invoice.LastError = ex.Message.Length <= 500 ? ex.Message : ex.Message[..500];
            if (rejected || invoice.Attempts >= Math.Max(1, options.Value.MaxAttempts))
            {
                invoice.ReviewRequiredAt = Now;
                outbox.Add(new SalesInvoiceReviewRequired(invoice.Id, invoice.OrderId, invoice.LastError));
            }
            else
                invoice.NextAttemptAt = SalesInvoiceRules.NextAttempt(Now, invoice.Attempts);
        }

        invoice.LockedUntil = null;
        Touch(invoice);
        await db.SaveChangesAsync(CancellationToken.None);
        return invoice.Status == SalesInvoiceStatus.Issued;
    }

    private async Task<SalesInvoice> BuildAsync(es.Order order, CancellationToken cancellationToken)
    {
        var currency = CurrencyPrecision.Normalize(order.Currency);
        var lines = SalesInvoiceRules.Lines(order.OrderItems);
        var vat = await settings.GetIntAsync(BusinessSettingKeys.InvoiceVatRatePercent, cancellationToken);
        // Người mua: khai cho đơn > mặc định của khách > người nhận hàng (cá nhân)
        var buyer = InvoiceBuyerRules.Resolve(
            await db.Set<OrderInvoiceInfo>().AsNoTracking().FirstOrDefaultAsync(x => x.OrderId == order.Id, cancellationToken),
            await db.Set<CustomerInvoiceProfile>().AsNoTracking().FirstOrDefaultAsync(x => x.UserId == order.UserID, cancellationToken),
            order.ReceiverName, order.user?.Email, order.ShippingAddress);
        var amounts = SalesInvoiceRules.SplitVat(lines.Sum(x => x.Amount), vat, CurrencyPrecision.GetDecimals(currency));
        var now = Now;
        var invoice = new SalesInvoice
        {
            OrderId = order.Id,
            Reference = $"ORDER-{order.Id}",
            Status = SalesInvoiceStatus.Pending,
            Currency = currency,
            TotalAmount = amounts.Total,
            AmountBeforeTax = amounts.BeforeTax,
            TaxAmount = amounts.Tax,
            VatRatePercent = vat,
            LinesJson = JsonSerializer.Serialize(lines),
            CreatedAt = now,
            UpdatedAt = now
        };
        SetBuyer(invoice, buyer);
        return invoice;
    }

    private static void SetBuyer(SalesInvoice invoice, InvoiceBuyer buyer)
    {
        invoice.BuyerType = buyer.Type;
        invoice.BuyerName = buyer.Name;
        invoice.BuyerTaxCode = buyer.TaxCode;
        invoice.BuyerAddress = buyer.Address;
        invoice.BuyerEmail = buyer.Email;
    }

    private Task<es.Order?> LoadOrderAsync(int orderId, CancellationToken cancellationToken) =>
        db.Set<es.Order>().AsNoTracking()
            .Include(x => x.user)
            .Include(x => x.OrderItems).ThenInclude(x => x.ProductVariants).ThenInclude(x => x.Product)
            .Include(x => x.OrderItems).ThenInclude(x => x.AddOns)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == orderId, cancellationToken);

    private static EInvoiceIssueRequest ToRequest(SalesInvoice x) => new(
        x.Reference, x.Currency, x.TotalAmount, x.AmountBeforeTax, x.TaxAmount, x.VatRatePercent,
        x.BuyerType, x.BuyerName, x.BuyerEmail, x.BuyerAddress, x.BuyerTaxCode,
        JsonSerializer.Deserialize<List<SalesInvoiceLine>>(x.LinesJson) ?? []);

    private void Touch(SalesInvoice invoice)
    {
        invoice.UpdatedAt = Now;
        invoice.Version++;
    }

    private static NotFoundException NotFound() => new("Không tìm thấy hóa đơn.");

    private static SalesInvoiceDto ToDto(SalesInvoice x) => new()
    {
        InvoiceId = x.Id,
        OrderId = x.OrderId,
        Reference = x.Reference,
        Status = x.Status,
        ProviderCode = x.ProviderCode,
        InvoiceNo = x.InvoiceNo,
        Series = x.Series,
        LookupCode = x.LookupCode,
        IssuedAt = x.IssuedAt,
        Currency = x.Currency,
        TotalAmount = x.TotalAmount,
        AmountBeforeTax = x.AmountBeforeTax,
        TaxAmount = x.TaxAmount,
        VatRatePercent = x.VatRatePercent,
        BuyerType = x.BuyerType,
        BuyerName = x.BuyerName,
        BuyerTaxCode = x.BuyerTaxCode,
        BuyerAddress = x.BuyerAddress,
        BuyerEmail = x.BuyerEmail,
        Lines = JsonSerializer.Deserialize<List<SalesInvoiceLine>>(x.LinesJson) ?? [],
        Attempts = x.Attempts,
        NextAttemptAt = x.NextAttemptAt,
        LastError = x.LastError,
        ReviewRequiredAt = x.ReviewRequiredAt,
        AdjustmentRequiredAt = x.AdjustmentRequiredAt,
        CancelledAt = x.CancelledAt,
        CancelReason = x.CancelReason,
        CreatedAt = x.CreatedAt
    };
}
