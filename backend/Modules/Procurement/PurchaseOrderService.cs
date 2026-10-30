using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

// PO (P1, design/procurement.md): Admin tạo / sửa (Draft) / chốt / điều chỉnh số đặt / đóng thiếu / hủy; Admin hoặc
// Warehouse của kho nhận ghi phiếu nhập theo đợt (PurchaseOrderService.Receipts.cs). PO chỉ lưu dữ liệu, không gửi
// cho đối tác (quyết định user). Mọi thay đổi tăng PurchaseOrder.Version (ConcurrencyCheck) → thao tác đồng thời 409.
public interface IPurchaseOrderService
{
    Task<PagedResult<PurchaseOrderDto>> QueryAsync(PurchaseOrderQueryDto query, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDto> GetAsync(int id, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDto> CreateAsync(PurchaseOrderUpsertDto dto, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDto> UpdateDraftAsync(int id, PurchaseOrderUpsertDto dto, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDto> IssueAsync(int id, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDto> ChangeOrderedQtyAsync(int id, int lineId, int orderedQty, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDto> CloseShortAsync(int id, string reason, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDto> CancelAsync(int id, string reason, CancellationToken cancellationToken = default);

    // Nhận hàng (Admin thấy giá; Warehouse của kho nhận không thấy giá)
    Task<PagedResult<PurchaseOrderDto>> QueryForReceivingAsync(PurchaseOrderQueryDto query, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDto> GetForReceivingAsync(int id, CancellationToken cancellationToken = default);
    Task<GoodsReceiptDto> CreateReceiptAsync(int id, CreateGoodsReceiptDto dto, CancellationToken cancellationToken = default);
    // P4: quét mã khi nhận hàng → dòng PO tương ứng (không giá với Warehouse)
    Task<PurchaseOrderLineDto> FindLineByCodeAsync(int id, string? code, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDto> DecideExcessAsync(int receiptLineId, bool approve, string reason, CancellationToken cancellationToken = default);
    Task<List<IncomingStockDto>> GetIncomingAsync(int? productVariantId, CancellationToken cancellationToken = default);

    // Thanh toán đối tác (P3a, Admin)
    Task<PurchaseOrderDto> RecordPaymentAsync(int id, PartnerPaymentInputDto dto, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDto> VoidPaymentAsync(int paymentId, string reason, CancellationToken cancellationToken = default);
    Task<PartnerPayablesDto> GetPartnerPayablesAsync(int partnerId, CancellationToken cancellationToken = default);

    // Gửi PO cho đối tác (P5, Admin): trang in HTML, gửi email, nhật ký gửi
    Task<string> RenderDocumentAsync(int id, CancellationToken cancellationToken = default);
    Task<(string FileName, byte[] Content)> RenderPdfAsync(int id, CancellationToken cancellationToken = default);
    Task<PurchaseOrderDispatchDto> SendToPartnerAsync(int id, SendPurchaseOrderDto dto, CancellationToken cancellationToken = default);
    Task<List<PurchaseOrderDispatchDto>> ListDispatchesAsync(int id, CancellationToken cancellationToken = default);
}

public partial class PurchaseOrderService(
    StoreDbContext db,
    IUnitOfWork unitOfWork,
    IInventoryService inventory,
    IPurchaseUnitService purchaseUnits,
    IWarehouseScope warehouseScope,
    ICurrentUserService currentUser,
    IOptions<StoreCurrencyOptions> currency,
    TimeProvider timeProvider,
    IVariantLookupService variantLookup,
    IEmailSender emailSender,
    IOptions<StoreProfileOptions> storeProfile,
    ILogger<PurchaseOrderService> logger,
    IReasonTemplateService reasons) : IPurchaseOrderService
{
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;
    private bool IsAdmin => currentUser.IsInRole("Admin");

    public async Task<PagedResult<PurchaseOrderDto>> QueryAsync(PurchaseOrderQueryDto query, CancellationToken cancellationToken = default) =>
        await PageAsync(db.Set<PurchaseOrder>().AsNoTracking(), query, includePrices: true, cancellationToken);

    public async Task<PurchaseOrderDto> GetAsync(int id, CancellationToken cancellationToken = default) =>
        ToDto(await LoadAsync(id, tracked: false, cancellationToken), includePrices: true);

    public async Task<PurchaseOrderDto> CreateAsync(PurchaseOrderUpsertDto dto, CancellationToken cancellationToken = default)
    {
        var now = Now;
        var po = new PurchaseOrder
        {
            Code = await NextCodeAsync(now, cancellationToken),
            Status = PurchaseOrderStatus.Draft,
            Currency = CurrencyPrecision.Normalize(currency.Value.BaseCurrency),
            CreatedByUserId = currentUser.UserId,
            CreatedAt = now
        };
        await ApplyDraftAsync(po, dto, cancellationToken);

        db.Set<PurchaseOrder>().Add(po);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(po.Id, cancellationToken);
    }

    // Chỉ Draft sửa tự do (thay toàn bộ dòng); sau khi chốt chỉ đổi số đặt từng dòng (ChangeOrderedQtyAsync)
    public async Task<PurchaseOrderDto> UpdateDraftAsync(int id, PurchaseOrderUpsertDto dto, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: true, cancellationToken);
        if (po.Status != PurchaseOrderStatus.Draft)
            throw new BadRequestException("Chỉ sửa được PO nháp; PO đã chốt chỉ điều chỉnh số lượng đặt.");

        db.Set<PurchaseOrderLine>().RemoveRange(po.Lines);
        po.Lines.Clear();
        await ApplyDraftAsync(po, dto, cancellationToken);
        Touch(po);

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<PurchaseOrderDto> IssueAsync(int id, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: true, cancellationToken);
        if (po.Status != PurchaseOrderStatus.Draft)
            throw new BadRequestException("PO đã được chốt.");
        if (po.Lines.Count == 0)
            throw new BadRequestException("PO cần ít nhất một dòng hàng.");
        if (!po.Partner.IsActive)
            throw new BadRequestException("Đối tác đã ngừng hợp tác.");

        po.Status = PurchaseOrderStatus.Issued;
        po.IssuedAt = Now;
        Touch(po);

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    // Điều chỉnh PO (quyết định 3): tăng/giảm số đặt của dòng sau khi chốt, không nhỏ hơn số đã nhận
    public async Task<PurchaseOrderDto> ChangeOrderedQtyAsync(int id, int lineId, int orderedQty, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: true, cancellationToken);
        if (!PurchaseOrderRules.IsOpenForReceiving(po.Status))
            throw new BadRequestException("Chỉ điều chỉnh số lượng của PO đã chốt và chưa đóng.");

        var line = po.Lines.FirstOrDefault(x => x.Id == lineId)
            ?? throw new NotFoundException("Không tìm thấy dòng hàng trong PO.");
        if (orderedQty < line.ReceivedQty)
            throw new BadRequestException($"Số lượng đặt không được nhỏ hơn số đã nhận ({line.ReceivedQty}).");

        if (line.PurchaseUnitFactor is { } factor)
            line.PurchaseQty = PurchaseUnitRules.PurchaseQuantity(orderedQty, factor);
        line.OrderedQty = orderedQty;
        Recalculate(po);
        po.Status = PurchaseOrderRules.StatusAfterReceipt(po.Lines);
        Touch(po);

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    // Đóng khi còn thiếu (đối tác không giao tiếp, hai bên thỏa thuận ngoài): bắt buộc lý do, lưu người/thời điểm
    public async Task<PurchaseOrderDto> CloseShortAsync(int id, string reason, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: true, cancellationToken);
        if (!PurchaseOrderRules.IsOpenForReceiving(po.Status))
            throw new BadRequestException("Chỉ đóng được PO đang chờ nhận hàng.");
        if (po.Receipts.SelectMany(x => x.Lines).Any(x => x.ExcessStatus == ExcessStatus.Pending))
            throw new BadRequestException("Còn phần giao dư chờ duyệt, hãy xử lý trước khi đóng PO.");

        Close(po, PurchaseOrderStatus.ClosedShort, reason);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    // Hủy: chỉ khi chưa nhận gì (đã nhận → đóng thiếu, giữ lịch sử nhập kho)
    public async Task<PurchaseOrderDto> CancelAsync(int id, string reason, CancellationToken cancellationToken = default)
    {
        var po = await LoadAsync(id, tracked: true, cancellationToken);
        if (po.Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Issued) || po.Receipts.Count > 0)
            throw new BadRequestException("Chỉ hủy được PO chưa nhận hàng; PO đã nhận một phần hãy đóng thiếu.");

        Close(po, PurchaseOrderStatus.Cancelled, reason);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    // ---------- helpers ----------

    private void Close(PurchaseOrder po, PurchaseOrderStatus status, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new BadRequestException("Cần nhập lý do.");
        po.Status = status;
        po.CloseReason = reason.Trim();
        po.ClosedAt = Now;
        po.ClosedByUserId = currentUser.UserId;
        Touch(po);
    }

    private void Touch(PurchaseOrder po)
    {
        po.Version++;
        po.UpdatedAt = Now;
    }

    private async Task ApplyDraftAsync(PurchaseOrder po, PurchaseOrderUpsertDto dto, CancellationToken cancellationToken)
    {
        var partner = await db.Set<Partner>().FirstOrDefaultAsync(x => x.Id == dto.PartnerId, cancellationToken)
            ?? throw new BadRequestException("Không tìm thấy đối tác.");
        if (!partner.IsActive)
            throw new BadRequestException("Đối tác đã ngừng hợp tác.");
        if (!await db.Set<Warehouse>().AnyAsync(x => x.Id == dto.WarehouseId, cancellationToken))
            throw new BadRequestException("Kho nhận không tồn tại.");
        if (dto.ReplenishmentRequestId is { } requestId)
            ReplenishmentRules.EnsureFulfillable(await db.Set<ReplenishmentRequest>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == requestId, cancellationToken)
                ?? throw new NotFoundException("Không tìm thấy yêu cầu bổ sung hàng."), dto.WarehouseId);

        var lines = dto.Lines ?? [];
        if (lines.Count == 0)
            throw new BadRequestException("PO cần ít nhất một dòng hàng.");
        if (lines.Any(x => (x.PurchaseUnitId == null ? x.OrderedQty <= 0 : x.PurchaseQty is null or <= 0) || x.UnitPrice < 0 || x.DiscountAmount < 0 || x.TaxRate is < 0 or > 100))
            throw new BadRequestException("Số lượng phải > 0; đơn giá, chiết khấu không âm; VAT từ 0 đến 100 %.");
        if (lines.Any(x => x.PurchaseUnitId == null && x.PurchaseQty != null))
            throw new BadRequestException("Số lượng mua cần đi kèm đơn vị mua.");
        if (lines.Any(x => x.PurchaseUnitId != null && decimal.Round(x.UnitPrice, 2) != x.UnitPrice))
            throw new BadRequestException("Đơn giá mua tối đa 2 chữ số thập phân.");
        if (lines.GroupBy(x => x.ProductVariantId).Any(g => g.Count() > 1))
            throw new BadRequestException("Mỗi variant chỉ một dòng trong PO (gộp số lượng).");

        var variantIds = lines.Select(x => x.ProductVariantId).ToList();
        if (await db.Set<ProductVariants>().CountAsync(x => variantIds.Contains(x.Id), cancellationToken) != variantIds.Count)
            throw new BadRequestException("Có sản phẩm (variant) không tồn tại; tạo sản phẩm trước khi đặt.");
        if (dto.OtherCosts < 0)
            throw new BadRequestException("Chi phí khác không được âm.");

        po.PartnerId = partner.Id;
        po.Partner = partner;
        po.Kind = dto.Kind;
        po.WarehouseId = dto.WarehouseId;
        po.ReplenishmentRequestId = dto.ReplenishmentRequestId;
        po.ExpectedAt = dto.ExpectedAt;
        po.PaymentTerms = string.IsNullOrWhiteSpace(dto.PaymentTerms) ? null : dto.PaymentTerms.Trim();
        po.Note = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim();
        po.OtherCosts = dto.OtherCosts;

        foreach (var input in lines)
        {
            var line = new PurchaseOrderLine
            {
                ProductVariantId = input.ProductVariantId,
                SupplierSku = string.IsNullOrWhiteSpace(input.SupplierSku) ? null : input.SupplierSku.Trim(),
                Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim(),
                OrderedQty = input.OrderedQty,
                UnitPrice = input.UnitPrice,
                DiscountAmount = input.DiscountAmount,
                TaxRate = input.TaxRate
            };
            // 1e-1: đặt theo đơn vị mua → chụp đơn vị + hệ số; số gốc = SL mua × hệ số; giá gốc chỉ để hiển thị
            if (input.PurchaseUnitId is { } unitId)
            {
                var unit = await purchaseUnits.ResolveAsync(input.ProductVariantId, unitId, cancellationToken);
                (line.PurchaseUnitId, line.PurchaseUnitName, line.PurchaseUnitFactor, line.PurchaseQty, line.PurchaseUnitPrice) =
                    (unit.PurchaseUnitId, unit.Name, unit.Factor, input.PurchaseQty, input.UnitPrice);
                line.OrderedQty = PurchaseUnitRules.BaseQuantity(input.PurchaseQty!.Value, unit.Factor);
                if (input.OrderedQty != 0 && input.OrderedQty != line.OrderedQty)
                    throw new BadRequestException("Số lượng gốc không khớp số lượng mua nhân hệ số quy đổi.");
                line.UnitPrice = PurchaseUnitRules.BaseUnitPrice(input.UnitPrice, unit.Factor);
            }
            po.Lines.Add(line);
        }

        Recalculate(po);
    }

    private static void Recalculate(PurchaseOrder po)
    {
        foreach (var line in po.Lines)
            line.LineTotal = PurchaseOrderRules.LineAmounts(line, po.Currency).LineTotal;

        var totals = PurchaseOrderRules.OrderTotals(po.Lines, po.OtherCosts, po.Currency);
        po.SubTotal = totals.SubTotal;
        po.DiscountTotal = totals.DiscountTotal;
        po.TaxTotal = totals.TaxTotal;
        po.GrandTotal = totals.GrandTotal;
    }

    // PO-2026-0001: số thứ tự trong năm; 2 PO tạo cùng lúc trùng mã → unique index chặn (409, tạo lại)
    private async Task<string> NextCodeAsync(DateTime now, CancellationToken cancellationToken)
    {
        var prefix = $"PO-{now.Year}-";
        var count = await db.Set<PurchaseOrder>().CountAsync(x => x.Code.StartsWith(prefix), cancellationToken);
        return $"{prefix}{count + 1:0000}";
    }

    private async Task<PurchaseOrder> LoadAsync(int id, bool tracked, CancellationToken cancellationToken)
    {
        var q = db.Set<PurchaseOrder>()
            .Include(x => x.Partner)
            .Include(x => x.Lines).ThenInclude(x => x.ProductVariant).ThenInclude(x => x.Product)
            .Include(x => x.Receipts).ThenInclude(x => x.Lines).ThenInclude(x => x.PurchaseOrderLine)
            .Include(x => x.Payments)
            .AsSplitQuery();

        return await (tracked ? q : q.AsNoTracking()).FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy PO.");
    }

    private async Task<PagedResult<PurchaseOrderDto>> PageAsync(IQueryable<PurchaseOrder> q, PurchaseOrderQueryDto query, bool includePrices, CancellationToken cancellationToken)
    {
        var (page, size) = ProcurementPaging.Normalize(query.CurrentPage, query.PageSize);
        if (query.Status is { } status) q = q.Where(x => x.Status == status);
        if (query.PartnerId is { } partnerId) q = q.Where(x => x.PartnerId == partnerId);
        if (query.WarehouseId is { } warehouseId) q = q.Where(x => x.WarehouseId == warehouseId);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            q = q.Where(x => x.Code.Contains(search) || x.Partner.Name.Contains(search));
        }

        var total = await q.CountAsync(cancellationToken);
        var items = await q
            .Include(x => x.Partner)
            .Include(x => x.Lines).ThenInclude(x => x.ProductVariant).ThenInclude(x => x.Product)
            .Include(x => x.Receipts).ThenInclude(x => x.Lines).ThenInclude(x => x.PurchaseOrderLine)
            .Include(x => x.Payments)
            .AsSplitQuery()
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * size).Take(size)
            .ToListAsync(cancellationToken);

        return ProcurementPaging.Page(items.Select(x => ToDto(x, includePrices)).ToList(), total, page, size);
    }

    // Một chỗ map PO → DTO; includePrices = false cho người nhận hàng không phải Admin (quyết định 4)
    private static PurchaseOrderDto ToDto(PurchaseOrder po, bool includePrices) => new PurchaseOrderDto()
    {
        PurchaseOrderId = po.Id,
        Code = po.Code,
        PartnerId = po.PartnerId,
        PartnerName = po.Partner?.Name ?? "",
        Kind = po.Kind,
        WarehouseId = po.WarehouseId,
        ReplenishmentRequestId = po.ReplenishmentRequestId,
        Status = po.Status,
        CreatedAt = po.CreatedAt,
        IssuedAt = po.IssuedAt,
        ExpectedAt = po.ExpectedAt,
        Currency = po.Currency,
        PaymentTerms = includePrices ? po.PaymentTerms : null,
        Note = po.Note,
        CloseReason = po.CloseReason,
        ClosedAt = po.ClosedAt,
        SubTotal = includePrices ? po.SubTotal : null,
        DiscountTotal = includePrices ? po.DiscountTotal : null,
        TaxTotal = includePrices ? po.TaxTotal : null,
        OtherCosts = includePrices ? po.OtherCosts : null,
        GrandTotal = includePrices ? po.GrandTotal : null,
        HasPendingExcess = po.Receipts.SelectMany(x => x.Lines).Any(x => x.ExcessStatus == ExcessStatus.Pending),
        Lines = po.Lines.OrderBy(x => x.Id).Select(x => new PurchaseOrderLineDto
        {
            LineId = x.Id,
            ProductVariantId = x.ProductVariantId,
            Sku = x.ProductVariant?.SKU ?? "",
            Barcode = x.ProductVariant?.Barcode,
            ProductName = x.ProductVariant?.Product?.ProductName ?? "",
            SupplierSku = x.SupplierSku,
            Description = x.Description,
            OrderedQty = x.OrderedQty,
            ReceivedQty = x.ReceivedQty,
            RejectedQty = x.RejectedQty,
            RemainingQty = Math.Max(x.OrderedQty - x.ReceivedQty, 0),
            PurchaseUnitId = x.PurchaseUnitId,
            PurchaseUnitName = x.PurchaseUnitName,
            PurchaseUnitFactor = x.PurchaseUnitFactor,
            PurchaseQty = x.PurchaseQty,
            PurchaseUnitPrice = includePrices ? x.PurchaseUnitPrice : null,
            UnitPrice = includePrices ? x.UnitPrice : null,
            DiscountAmount = includePrices ? x.DiscountAmount : null,
            TaxRate = includePrices ? x.TaxRate : null,
            LineTotal = includePrices ? x.LineTotal : null
        }).ToList(),
        Receipts = po.Receipts.OrderBy(x => x.Number).Select(ToDto).ToList()
    }.WithPayments(po, includePrices);

    private static GoodsReceiptDto ToDto(GoodsReceipt receipt) => new()
    {
        ReceiptId = receipt.Id,
        Number = receipt.Number,
        DeliveryNoteNo = receipt.DeliveryNoteNo,
        Note = receipt.Note,
        ReceivedByUserId = receipt.ReceivedByUserId,
        ReceivedAt = receipt.ReceivedAt,
        Lines = receipt.Lines.OrderBy(x => x.Id).Select(x => new GoodsReceiptLineDto
        {
            ReceiptLineId = x.Id,
            PurchaseOrderLineId = x.PurchaseOrderLineId,
            ProductVariantId = x.PurchaseOrderLine?.ProductVariantId ?? 0,
            DeliveredQty = x.DeliveredQty,
            AcceptedQty = x.AcceptedQty,
            RejectedQty = x.RejectedQty,
            RejectReason = x.RejectReason,
            ExcessQty = x.ExcessQty,
            ExcessStatus = x.ExcessStatus,
            ExcessDecisionReason = x.ExcessDecisionReason
        }).ToList()
    };
}
