using System.Text.Json;
using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

public sealed record SalesInvoiceIssued(int InvoiceId, int OrderId, string InvoiceNo, string LookupCode) : DomainEvent;
public sealed record SalesInvoiceReviewRequired(int InvoiceId, int OrderId, string Reason) : DomainEvent;
// E5: điều chỉnh / thay thế cần kế toán làm tay (API thất bại / không hỗ trợ); ReminderCount > 0 = lần nhắc lại
public sealed record SalesInvoiceAdjustmentRequired(int InvoiceId, int OrderId, int AdjustmentId, string Reason, int ReminderCount) : DomainEvent;

// P6: một nơi tạo + phát hành hóa đơn bán hàng. Tự động: đơn tới thời điểm lập (SalesInvoiceTimingRules) → tạo Pending
// (handler sự kiện) → worker phát hành qua IEInvoiceProvider (retry + backoff, đối soát theo mã tham chiếu).
// Ngoại lệ cho kế toán (Admin): phát hành lại ngay, tạo tay, hủy; danh sách lỗi / cần xem / cần điều chỉnh.
public interface ISalesInvoiceService
{
    // trigger: sự kiện gây ra lần gọi; hồ sơ phát hành của đơn quyết định có lập ở sự kiện này không (InvoiceIssuePolicy)
    Task EnsureForOrderAsync(int orderId, InvoiceTrigger trigger, CancellationToken cancellationToken = default);
    Task<int> ProcessDueAsync(CancellationToken cancellationToken = default);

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
    EInvoiceProviderSelector providers,
    IOptions<EInvoiceOptions> options,
    IBusinessSettingsService settings,
    IDomainEventOutbox outbox,
    ICurrentUserService currentUser,
    TimeProvider timeProvider,
    ILogger<SalesInvoiceService> logger,
    IReasonTemplateService reasons,
    IInvoiceIssuerProfileService issuers,
    IInvoiceSaleTime saleTime,
    IOptions<StatisticsOptions> clock) : ISalesInvoiceService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task EnsureForOrderAsync(int orderId, InvoiceTrigger trigger, CancellationToken cancellationToken = default)
    {
        if (await db.Set<SalesInvoice>().AnyAsync(x => x.OrderId == orderId, cancellationToken))
            return;
        var order = await LoadOrderAsync(orderId, cancellationToken);
        if (order == null || !SalesInvoiceTimingRules.IsDue(order.OrderFulfillmentStatus))
            return;
        var issuer = await issuers.ResolveAsync(order.StoreId, cancellationToken);
        if (!InvoiceIssuePolicy.CreatesOn(trigger, issuer.Timing))
            return;

        await AddOnceAsync(order, issuer, cancellationToken);
    }

    // ⚙️ Một hóa đơn / đơn (unique OrderId): sự kiện và kế toán tạo tay song song → bên thua thấy hóa đơn của bên kia, không lỗi 500
    private async Task AddOnceAsync(es.Order order, ResolvedIssuer issuer, CancellationToken cancellationToken)
    {
        db.Set<SalesInvoice>().Add(await BuildAsync(order, issuer, cancellationToken));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Bên kia đã tạo → không có gì để làm; lỗi khác → ném lại
            db.ChangeTracker.Clear();
            if (!await db.Set<SalesInvoice>().AsNoTracking().AnyAsync(x => x.OrderId == order.Id, CancellationToken.None))
                throw;
        }
    }

    public async Task<int> ProcessDueAsync(CancellationToken cancellationToken = default)
    {
        // Chưa có adapter nào: hóa đơn nằm chờ, không quay vòng vô ích. Có adapter: mỗi hồ sơ tự chọn nhà cung cấp (TryIssueAsync bỏ qua hồ sơ chưa chọn)
        if (!providers.AnyRegistered)
            return 0;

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
        // Kế toán tạo tay: không chờ sự kiện — lập ngay nếu đơn đã tới thời điểm (giao / bán tại quầy)
        if (!await db.Set<SalesInvoice>().AnyAsync(x => x.OrderId == orderId, cancellationToken))
            await AddOnceAsync(order, await issuers.ResolveAsync(order.StoreId, cancellationToken), cancellationToken);
        var invoice = await db.Set<SalesInvoice>().AsNoTracking().FirstAsync(x => x.OrderId == orderId, cancellationToken);
        if (invoice.Status is SalesInvoiceStatus.Pending or SalesInvoiceStatus.Failed)
            await TryIssueAsync(invoice.Id, cancellationToken);   // hồ sơ chưa chọn nhà cung cấp → nằm chờ
        return await GetAsync(invoice.Id, cancellationToken);
    }

    // Kế toán bấm "phát hành lại": bỏ cờ cần xem, thử ngay (vẫn qua claim → không gọi trùng với worker)
    public async Task<SalesInvoiceDto> RetryAsync(int id, CancellationToken cancellationToken = default)
    {
        var invoice = await db.Set<SalesInvoice>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken) ?? throw NotFound();
        if (providers.For((await IssuerOfAsync(invoice.OrderId, cancellationToken)).ProviderCode) == null)
            throw new BadRequestException("Chưa cấu hình nhà cung cấp hóa đơn điện tử cho hồ sơ phát hành (hoặc EInvoice:Provider).");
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
                var provider = providers.For(invoice.ProviderCode)
                    ?? throw new BadRequestException($"Nhà cung cấp {invoice.ProviderCode} của hóa đơn không còn được cấu hình.");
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
        // Chỉ bản đã có số (phát hành qua nhà cung cấp hoặc kế toán làm tay); bản chờ / lỗi chưa phải hóa đơn
        var adjustments = await db.Set<SalesInvoiceAdjustment>().AsNoTracking()
            .Where(x => x.SalesInvoiceId == invoice.Id && x.InvoiceNo != null &&
                        (x.Status == SalesInvoiceAdjustmentStatus.Issued || x.Status == SalesInvoiceAdjustmentStatus.ManualDone))
            .OrderBy(x => x.IssuedAt).ThenBy(x => x.Id)
            .Select(x => new CustomerInvoiceAdjustmentDto
            {
                Kind = x.Kind, InvoiceNo = x.InvoiceNo!, Series = x.Series, LookupCode = x.LookupCode,
                IssuedAt = x.IssuedAt, TotalAmount = x.TotalAmount
            })
            .ToListAsync(cancellationToken);
        return new CustomerInvoiceDto
        {
            OrderId = orderId, BuyerType = invoice.BuyerType, BuyerName = invoice.BuyerName, BuyerTaxCode = invoice.BuyerTaxCode,
            InvoiceNo = invoice.InvoiceNo!, Series = invoice.Series, LookupCode = invoice.LookupCode,
            IssuedAt = invoice.IssuedAt, TotalAmount = invoice.TotalAmount, Currency = invoice.Currency,
            Adjustments = adjustments
        };
    }

    // ⚙️ Claim bằng UPDATE có điều kiện (chỉ 1 worker / 1 request giữ hóa đơn); dòng Issuing quá hạn khóa được nhặt lại
    private async Task<bool> TryIssueAsync(int id, CancellationToken cancellationToken)
    {
        var target = await db.Set<SalesInvoice>().AsNoTracking().Where(x => x.Id == id).Select(x => new { x.IssuerProfileId, x.OrderId }).FirstAsync(cancellationToken);
        var issuer = await IssuerOfAsync(target.OrderId, cancellationToken);
        var provider = providers.For(issuer.ProviderCode);
        if (provider == null)
            return false;
        // ⚙️ Fail closed (E2 + E6): nhà cung cấp thật chỉ phát hành khi kế toán đã duyệt hồ sơ VÀ kiểm tự động không còn lỗi
        // (vd. sang năm mới mà ký hiệu vẫn năm cũ)
        if (!issuer.RegimeConfirmed && provider is not FakeEInvoiceProvider)
        {
            await MarkReviewAsync(id, target.OrderId, "Hồ sơ phát hành / diện pháp lý chưa được kế toán xác nhận.", cancellationToken);
            return false;
        }
        if (issuer.Problems is { Count: > 0 } problems && provider is not FakeEInvoiceProvider)
        {
            await MarkReviewAsync(id, target.OrderId, "Hồ sơ phát hành còn lỗi: " + string.Join(" ", problems), cancellationToken);
            return false;
        }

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
            result ??= await provider.IssueAsync(ToRequest(invoice, issuer), cancellationToken);

            invoice.Status = SalesInvoiceStatus.Issued;
            invoice.ProviderCode = provider.Code;
            invoice.InvoiceNo = result.InvoiceNo;
            invoice.Series = result.Series;
            invoice.LookupCode = result.LookupCode;
            invoice.IssuedAt = result.IssuedAt;
            invoice.LastError = null;
            invoice.NextAttemptAt = null;
            outbox.Add(new SalesInvoiceIssued(invoice.Id, invoice.OrderId, result.InvoiceNo, result.LookupCode));
            // OF9: máy tính tiền + đồng bộ sang ngày khác ngày bán → đã phát hành (ngày bán) nhưng kế toán phải xem
            if (SalesInvoiceDateRules.IssuedLate(invoice.Kind, invoice.SoldAt, result.IssuedAt, TimeZoneInfo.FindSystemTimeZoneById(clock.Value.TimeZoneId)))
            {
                invoice.ReviewRequiredAt = Now;
                invoice.LastError = SalesInvoiceDateRules.LateNote(invoice.SoldAt!.Value, result.IssuedAt);
                outbox.Add(new SalesInvoiceReviewRequired(invoice.Id, invoice.OrderId, invoice.LastError));
            }
        }
        // ⚙️ Chỉ ứng dụng đang tắt thật (token đã hủy) mới thoát giữa chừng; timeout HttpClient (TaskCanceledException, token chưa hủy) = lỗi tạm thời có backoff
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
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

    private async Task MarkReviewAsync(int id, int orderId, string reason, CancellationToken cancellationToken)
    {
        var invoice = await db.Set<SalesInvoice>().FirstAsync(x => x.Id == id, cancellationToken);
        if (invoice.ReviewRequiredAt != null)
            return;
        invoice.ReviewRequiredAt = Now;
        invoice.LastError = reason;
        Touch(invoice);
        outbox.Add(new SalesInvoiceReviewRequired(id, orderId, reason));
        await db.SaveChangesAsync(cancellationToken);
    }

    // Hồ sơ phát hành của đơn (theo cửa hàng, lúc phát hành): quyết định nhà cung cấp cho worker và "phát hành lại"
    private async Task<ResolvedIssuer> IssuerOfAsync(int orderId, CancellationToken cancellationToken) =>
        await issuers.ResolveAsync(await db.Set<es.Order>().Where(x => x.Id == orderId).Select(x => x.StoreId).FirstAsync(cancellationToken), cancellationToken);

    private async Task<SalesInvoice> BuildAsync(es.Order order, ResolvedIssuer issuer, CancellationToken cancellationToken)
    {
        var currency = CurrencyPrecision.Normalize(order.Currency);
        var fallback = TaxRate.Default(await settings.GetIntAsync(BusinessSettingKeys.InvoiceVatRatePercent, cancellationToken));
        var rateOf = await TaxRatesAsync(order, fallback, cancellationToken);
        var lines = SalesInvoiceRules.Lines(order.OrderItems, rateOf, fallback, CurrencyPrecision.GetDecimals(currency));
        // Người mua: khai cho đơn > mặc định của khách > người nhận hàng (cá nhân)
        var buyer = InvoiceBuyerRules.Resolve(
            await db.Set<OrderInvoiceInfo>().AsNoTracking().FirstOrDefaultAsync(x => x.OrderId == order.Id, cancellationToken),
            await db.Set<CustomerInvoiceProfile>().AsNoTracking().FirstOrDefaultAsync(x => x.UserId == order.UserID, cancellationToken),
            order.ReceiverName, order.user?.Email, order.ShippingAddress);
        var amounts = SalesInvoiceRules.Totals(lines);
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
            VatRatePercent = SalesInvoiceRules.UniformRate(lines),
            IssuerProfileId = issuer.ProfileId,
            Kind = issuer.Kind,
            RegimeRuleVersion = string.IsNullOrEmpty(issuer.RegimeRuleVersion) ? null : issuer.RegimeRuleVersion,
            LinesJson = JsonSerializer.Serialize(lines),
            SoldAt = await saleTime.SoldAtAsync(order.Id, cancellationToken),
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

    // E4: thuế của từng dòng = nhóm thuế sản phẩm > danh mục > mặc định (TaxRateRules)
    private async Task<Func<es.OrderItem, TaxRate>> TaxRatesAsync(es.Order order, TaxRate fallback, CancellationToken cancellationToken)
    {
        var productIds = order.OrderItems.Select(x => x.ProductVariants?.ProductID).OfType<int>().Distinct().ToList();
        var products = await db.Set<ef.Product>().AsNoTracking().Where(x => productIds.Contains(x.Id))
            .Select(x => new { x.Id, x.TaxCategoryId, CategoryTax = x.Category.TaxCategoryId }).ToDictionaryAsync(x => x.Id, cancellationToken);
        var taxIds = products.Values.SelectMany(x => new[] { x.TaxCategoryId, x.CategoryTax }).OfType<int>().Distinct().ToList();
        var taxes = await db.Set<TaxCategory>().AsNoTracking().Where(x => taxIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);
        return item =>
        {
            if (item.ProductVariants?.ProductID is not { } productId || !products.TryGetValue(productId, out var p))
                return fallback;
            return TaxRateRules.Resolve(
                p.TaxCategoryId is { } own ? taxes.GetValueOrDefault(own) : null,
                p.CategoryTax is { } cat ? taxes.GetValueOrDefault(cat) : null,
                fallback);
        };
    }

    private Task<es.Order?> LoadOrderAsync(int orderId, CancellationToken cancellationToken) =>
        db.Set<es.Order>().AsNoTracking()
            .Include(x => x.user)
            .Include(x => x.OrderItems).ThenInclude(x => x.ProductVariants).ThenInclude(x => x.Product)
            .Include(x => x.OrderItems).ThenInclude(x => x.AddOns)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == orderId, cancellationToken);

    private static EInvoiceIssueRequest ToRequest(SalesInvoice x, ResolvedIssuer issuer) => new(
        x.Reference, x.Currency, x.TotalAmount, x.AmountBeforeTax, x.TaxAmount, x.VatRatePercent,
        x.BuyerType, x.BuyerName, x.BuyerEmail, x.BuyerAddress, x.BuyerTaxCode,
        JsonSerializer.Deserialize<List<SalesInvoiceLine>>(x.LinesJson) ?? [],
        issuer.SellerName, issuer.SellerTaxCode, issuer.SellerAddress, issuer.TemplateCode, issuer.Series, x.Kind, x.SoldAt);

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
        Kind = x.Kind,
        IssuerProfileId = x.IssuerProfileId,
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
