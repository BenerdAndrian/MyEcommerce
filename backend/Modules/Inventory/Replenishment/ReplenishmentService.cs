using ef;
using es;
using Microsoft.EntityFrameworkCore;

// T9: nguồn gợi ý bổ sung hàng — lõi: hàng dưới ngưỡng; module cửa hàng: phiếu hẹn nhận hàng đổi đang chờ hàng
public interface IReplenishmentSuggestionSource
{
    Task<List<ReplenishmentSuggestionDto>> SuggestAsync(int warehouseId, CancellationToken ct = default);
}

public interface IReplenishmentService
{
    Task<ReplenishmentDto> CreateAsync(ReplenishmentCreateDto dto, CancellationToken ct = default);
    Task<List<ReplenishmentDto>> QueryAsync(ReplenishmentQueryDto query, CancellationToken ct = default);
    Task<ReplenishmentDto> GetAsync(int id, CancellationToken ct = default);
    Task<ReplenishmentDto> ApproveAsync(int id, ReplenishmentDecisionDto dto, CancellationToken ct = default);
    Task<ReplenishmentDto> RejectAsync(int id, ReplenishmentDecisionDto dto, CancellationToken ct = default);
    Task<ReplenishmentDto> CancelAsync(int id, CancellationToken ct = default);
    Task<ReplenishmentDto> CloseAsync(int id, ReplenishmentDecisionDto dto, CancellationToken ct = default);
    Task<List<ReplenishmentSuggestionDto>> SuggestAsync(int warehouseId, CancellationToken ct = default);
}

public interface IStockLevelService
{
    Task<List<ReorderPointDto>> GetReorderPointsAsync(int? warehouseId, CancellationToken ct = default);
    Task<ReorderPointDto> UpsertReorderPointAsync(ReorderPointUpsertDto dto, CancellationToken ct = default);
    Task DeleteReorderPointAsync(int id, CancellationToken ct = default);
    // Hàng chạm ngưỡng ở các kho người dùng phụ trách (Admin: mọi kho) — luôn xem được, kể cả khi tắt cảnh báo
    Task<List<LowStockItemDto>> GetLowStockAsync(int? warehouseId, CancellationToken ct = default);
    Task<LowStockAlertSettingDto> GetMyAlertSettingAsync(CancellationToken ct = default);
    Task<LowStockAlertSettingDto> SetMyAlertSettingAsync(bool enabled, CancellationToken ct = default);
    // Worker: mỗi kho có hàng chạm ngưỡng → nhắc 1 lần / ngày (nếu cảnh báo hệ thống bật). Trả số kho đã nhắc
    Task<int> SendDailyAlertsAsync(CancellationToken ct = default);
    // Nội bộ: hàng chạm ngưỡng của các kho (không kiểm quyền). fixedThreshold = báo cáo lọc nhanh theo số nhập (thay ngưỡng cấu hình)
    Task<List<LowStockItemDto>> LowStockForAsync(IReadOnlyCollection<int>? warehouseIds, int? fixedThreshold = null, CancellationToken ct = default);
}

public sealed class ReplenishmentService(
    StoreDbContext db,
    IStockOperators operators,
    ICurrentUserService currentUser,
    IDomainEventOutbox outbox,
    IEnumerable<IReplenishmentSuggestionSource> suggestionSources,
    TimeProvider timeProvider) : IReplenishmentService
{
    private bool IsAdmin => currentUser.IsInRole("Admin");
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    public async Task<ReplenishmentDto> CreateAsync(ReplenishmentCreateDto dto, CancellationToken ct = default)
    {
        if (!IsAdmin)
            await operators.EnsureCanOperateAsync(dto.WarehouseId, ct);
        if (!Enum.IsDefined(dto.Reason))
            throw new BadRequestException("Lý do bổ sung không hợp lệ.");
        var lines = ReplenishmentRules.Lines(dto.Lines);
        if (!await db.Set<Warehouse>().AnyAsync(x => x.Id == dto.WarehouseId && x.IsActive, ct))
            throw new NotFoundException("Không tìm thấy kho.");
        var variantIds = lines.Select(x => x.ProductVariantId).ToList();
        if (await db.Set<ProductVariants>().CountAsync(x => variantIds.Contains(x.Id), ct) != variantIds.Count)
            throw new NotFoundException("Không tìm thấy sản phẩm.");
        var now = Now;
        var request = new ReplenishmentRequest
        {
            WarehouseId = dto.WarehouseId, Status = ReplenishmentStatus.Submitted, Reason = dto.Reason,
            Note = StockTransferRules.Note(dto.Note, false, "Ghi chú"), RequestedByUserId = currentUser.UserId, RequestedAt = now, UpdatedAt = now,
            Lines = lines.Select(x => new ReplenishmentRequestLine { ProductVariantId = x.ProductVariantId, Quantity = x.Quantity }).ToList()
        };
        // ⚙️ Yêu cầu + sự kiện thông báo cùng một transaction (sự kiện cần id → lưu 2 lần)
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Add(request);
        await db.SaveChangesAsync(ct);
        outbox.Add(new ReplenishmentChanged(request.Id, request.Status));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await BuildAsync(request.Id, ct);
    }

    public async Task<List<ReplenishmentDto>> QueryAsync(ReplenishmentQueryDto query, CancellationToken ct = default)
    {
        var q = db.Set<ReplenishmentRequest>().AsNoTracking();
        if (!IsAdmin)
        {
            var mine = await operators.OperableWarehouseIdsAsync(ct);
            q = q.Where(x => mine.Contains(x.WarehouseId));
        }
        if (query.Status is { } status)
            q = q.Where(x => x.Status == status);
        if (query.WarehouseId is { } warehouseId)
            q = q.Where(x => x.WarehouseId == warehouseId);
        var ids = await q.OrderByDescending(x => x.Id).Take(Math.Clamp(query.Take, 1, 200)).Select(x => x.Id).ToListAsync(ct);
        var result = new List<ReplenishmentDto>();
        foreach (var id in ids)
            result.Add(await BuildAsync(id, ct));
        return result;
    }

    public async Task<ReplenishmentDto> GetAsync(int id, CancellationToken ct = default)
    {
        var warehouseId = await db.Set<ReplenishmentRequest>().Where(x => x.Id == id).Select(x => (int?)x.WarehouseId).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy yêu cầu bổ sung hàng.");
        if (!IsAdmin && !await operators.CanOperateAsync(warehouseId, ct))
            throw new NotFoundException("Không tìm thấy yêu cầu bổ sung hàng.");
        return await BuildAsync(id, ct);
    }

    public Task<ReplenishmentDto> ApproveAsync(int id, ReplenishmentDecisionDto dto, CancellationToken ct = default) =>
        DecideAsync(id, ReplenishmentStatus.Approved, [ReplenishmentStatus.Submitted], dto.Note, required: false, ct);

    public Task<ReplenishmentDto> RejectAsync(int id, ReplenishmentDecisionDto dto, CancellationToken ct = default) =>
        DecideAsync(id, ReplenishmentStatus.Rejected, [ReplenishmentStatus.Submitted], dto.Note, required: true, ct);

    public Task<ReplenishmentDto> CloseAsync(int id, ReplenishmentDecisionDto dto, CancellationToken ct = default) =>
        DecideAsync(id, ReplenishmentStatus.Closed, [ReplenishmentStatus.Approved], dto.Note, required: false, ct);

    // Người gửi hủy khi chưa duyệt (Admin cũng được)
    public async Task<ReplenishmentDto> CancelAsync(int id, CancellationToken ct = default)
    {
        var request = await db.Set<ReplenishmentRequest>().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Không tìm thấy yêu cầu bổ sung hàng.");
        if (!IsAdmin && request.RequestedByUserId != currentUser.UserId)
            throw new ForbiddenException("Chỉ người gửi hủy được yêu cầu.");
        if (request.Status != ReplenishmentStatus.Submitted)
            throw new ConflictException("Chỉ hủy được yêu cầu chưa duyệt.");
        (request.Status, request.UpdatedAt) = (ReplenishmentStatus.Cancelled, Now);
        outbox.Add(new ReplenishmentChanged(request.Id, request.Status));
        await SaveAsync(ct);
        return await BuildAsync(id, ct);
    }

    private async Task<ReplenishmentDto> DecideAsync(int id, ReplenishmentStatus to, ReplenishmentStatus[] from, string? note, bool required, CancellationToken ct)
    {
        if (!IsAdmin)
            throw new ForbiddenException("Chỉ Admin duyệt / từ chối / đóng yêu cầu bổ sung hàng.");
        var request = await db.Set<ReplenishmentRequest>().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Không tìm thấy yêu cầu bổ sung hàng.");
        if (!from.Contains(request.Status))
            throw new ConflictException($"Yêu cầu đang ở trạng thái {request.Status}.");
        var now = Now;
        (request.Status, request.DecidedByUserId, request.DecidedAt, request.UpdatedAt) = (to, currentUser.UserId, now, now);
        request.DecisionNote = StockTransferRules.Note(note, required, to == ReplenishmentStatus.Rejected ? "Lý do từ chối" : "Ghi chú") ?? request.DecisionNote;
        outbox.Add(new ReplenishmentChanged(request.Id, request.Status));
        await SaveAsync(ct);
        return await BuildAsync(id, ct);
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("Yêu cầu vừa được xử lý, vui lòng tải lại.");
        }
    }

    public async Task<List<ReplenishmentSuggestionDto>> SuggestAsync(int warehouseId, CancellationToken ct = default)
    {
        if (!IsAdmin)
            await operators.EnsureCanOperateAsync(warehouseId, ct);
        var all = new List<ReplenishmentSuggestionDto>();
        foreach (var source in suggestionSources)
            all.AddRange(await source.SuggestAsync(warehouseId, ct));
        // Một variant một gợi ý: lấy số lớn nhất (phiếu hẹn và dưới ngưỡng có thể trùng)
        var result = all.GroupBy(x => x.ProductVariantId).Select(g => g.OrderByDescending(x => x.SuggestedQuantity).First()).OrderBy(x => x.ProductVariantId).ToList();
        var ids = result.Select(x => x.ProductVariantId).ToList();
        var names = await db.Set<ProductVariants>().AsNoTracking().Where(v => ids.Contains(v.Id))
            .Select(v => new { v.Id, v.SKU, Name = v.Product.ProductName }).ToDictionaryAsync(v => v.Id, ct);
        foreach (var x in result)
            if (names.TryGetValue(x.ProductVariantId, out var n))
                (x.Sku, x.ProductName) = (n.SKU ?? "", n.Name);
        return result;
    }

    private async Task<ReplenishmentDto> BuildAsync(int id, CancellationToken ct)
    {
        var request = await db.Set<ReplenishmentRequest>().AsNoTracking().Include(x => x.Lines).SingleAsync(x => x.Id == id, ct);
        var variantIds = request.Lines.Select(x => x.ProductVariantId).ToList();
        var variants = await db.Set<ProductVariants>().AsNoTracking().Where(v => variantIds.Contains(v.Id))
            .Select(v => new { v.Id, v.SKU, Name = v.Product.ProductName }).ToDictionaryAsync(v => v.Id, ct);
        var poLines = await db.Set<PurchaseOrderLine>().AsNoTracking()
            .Where(x => x.PurchaseOrder.ReplenishmentRequestId == id && variantIds.Contains(x.ProductVariantId))
            .Select(x => new { x.PurchaseOrderId, x.ProductVariantId, x.OrderedQty, x.ReceivedQty, x.RejectedQty, x.PurchaseOrder.Status }).ToListAsync(ct);
        var transferLines = await db.Set<StockTransferLine>().AsNoTracking()
            .Join(db.Set<StockTransfer>().Where(t => t.ReplenishmentRequestId == id), l => l.StockTransferId, t => t.Id, (l, t) => new { l, t.Status, TransferId = t.Id })
            .Where(x => variantIds.Contains(x.l.ProductVariantId)).ToListAsync(ct);
        var stocks = await db.Set<Stock>().AsNoTracking().Where(x => x.WarehouseID == request.WarehouseId && variantIds.Contains(x.ProductVariantID))
            .ToDictionaryAsync(x => x.ProductVariantID, ct);
        var warehouseName = await db.Set<Warehouse>().Where(x => x.Id == request.WarehouseId).Select(x => x.WarehouseName).SingleAsync(ct);

        var lines = request.Lines.OrderBy(x => x.Id).Select(line =>
        {
            var po = poLines.Where(x => x.ProductVariantId == line.ProductVariantId).ToList();
            var tr = transferLines.Where(x => x.l.ProductVariantId == line.ProductVariantId).ToList();
            var openPo = po.Where(x => x.Status is PurchaseOrderStatus.Issued or PurchaseOrderStatus.PartiallyReceived)
                .Sum(x => Math.Max(0, x.OrderedQty - x.ReceivedQty - x.RejectedQty));
            var openTransfer = tr.Where(x => x.Status is StockTransferStatus.Approved).Sum(x => x.l.Quantity)
                + tr.Where(x => x.Status is StockTransferStatus.Shipped or StockTransferStatus.Discrepancy).Sum(x => StockTransferRules.InTransit(x.l));
            return new ReplenishmentLineDto
            {
                ProductVariantId = line.ProductVariantId, Sku = variants.GetValueOrDefault(line.ProductVariantId)?.SKU ?? "",
                ProductName = variants.GetValueOrDefault(line.ProductVariantId)?.Name ?? "", Quantity = line.Quantity,
                ReceivedQuantity = po.Sum(x => x.ReceivedQty) + tr.Sum(x => x.l.ReceivedQuantity),
                IncomingQuantity = openPo + openTransfer,
                CurrentAvailable = stocks.GetValueOrDefault(line.ProductVariantId)?.Available ?? 0
            };
        }).ToList();

        return new ReplenishmentDto
        {
            RequestId = request.Id, WarehouseId = request.WarehouseId, WarehouseName = warehouseName, Status = request.Status, Reason = request.Reason,
            Fulfillment = ReplenishmentRules.Fulfillment(lines.Select(x => (x.Quantity, x.ReceivedQuantity))),
            Note = request.Note, RequestedByUserId = request.RequestedByUserId, RequestedAt = request.RequestedAt, DecidedAt = request.DecidedAt,
            DecisionNote = request.DecisionNote, Lines = lines,
            PurchaseOrderIds = poLines.Select(x => x.PurchaseOrderId).Distinct().ToList(),
            TransferIds = transferLines.Select(x => x.TransferId).Distinct().ToList()
        };
    }
}

public sealed record ReplenishmentChanged(int RequestId, ReplenishmentStatus Status) : DomainEvent;

public sealed class StockLevelService(
    StoreDbContext db,
    IStockOperators operators,
    ICurrentUserService currentUser,
    IBusinessSettingsService settings,
    IDomainEventOutbox outbox,
    TimeProvider timeProvider) : IStockLevelService
{
    private bool IsAdmin => currentUser.IsInRole("Admin");

    public async Task<List<ReorderPointDto>> GetReorderPointsAsync(int? warehouseId, CancellationToken ct = default)
    {
        var q = db.Set<StockReorderPoint>().AsNoTracking();
        if (warehouseId != null)
            q = q.Where(x => x.WarehouseId == warehouseId || x.WarehouseId == null);
        // Tên kho / sản phẩm / SKU: subquery tương quan trong cùng một truy vấn (bảng ngưỡng không có navigation)
        return await q.OrderBy(x => x.Id).Select(x => new ReorderPointDto
        {
            ReorderPointId = x.Id, WarehouseId = x.WarehouseId, ProductVariantId = x.ProductVariantId, ProductId = x.ProductId, MinQuantity = x.MinQuantity, UpdatedAt = x.UpdatedAt,
            WarehouseName = db.Set<Warehouse>().Where(w => w.Id == x.WarehouseId).Select(w => w.WarehouseName).FirstOrDefault(),
            ProductName = x.ProductVariantId != null
                ? db.Set<ProductVariants>().Where(v => v.Id == x.ProductVariantId).Select(v => v.Product.ProductName).FirstOrDefault()
                : db.Set<Product>().Where(p => p.Id == x.ProductId).Select(p => p.ProductName).FirstOrDefault(),
            Sku = db.Set<ProductVariants>().Where(v => v.Id == x.ProductVariantId).Select(v => v.SKU).FirstOrDefault()
        }).ToListAsync(ct);
    }

    // T8: ngưỡng của một kho — người phụ trách kho đó hoặc Admin; ngưỡng mọi kho — chỉ Admin
    public async Task<ReorderPointDto> UpsertReorderPointAsync(ReorderPointUpsertDto dto, CancellationToken ct = default)
    {
        ReorderPointRules.EnsureTarget(dto);
        await EnsureCanSetAsync(dto.WarehouseId, ct);
        if (dto.ProductVariantId is { } variantId && !await db.Set<ProductVariants>().AnyAsync(x => x.Id == variantId, ct)
            || dto.ProductId is { } productId && !await db.Set<Product>().AnyAsync(x => x.Id == productId, ct))
            throw new NotFoundException("Không tìm thấy sản phẩm.");
        if (dto.WarehouseId is { } warehouseId && !await db.Set<Warehouse>().AnyAsync(x => x.Id == warehouseId, ct))
            throw new NotFoundException("Không tìm thấy kho.");
        var point = await db.Set<StockReorderPoint>().SingleOrDefaultAsync(x => x.WarehouseId == dto.WarehouseId
            && x.ProductVariantId == dto.ProductVariantId && x.ProductId == dto.ProductId, ct);
        if (point == null)
            db.Add(point = new StockReorderPoint { WarehouseId = dto.WarehouseId, ProductVariantId = dto.ProductVariantId, ProductId = dto.ProductId });
        (point.MinQuantity, point.UpdatedByUserId, point.UpdatedAt) = (dto.MinQuantity, currentUser.UserId, timeProvider.GetUtcNow().UtcDateTime);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("Ngưỡng này vừa được tạo, vui lòng tải lại.");
        }
        return (await GetReorderPointsAsync(null, ct)).Single(x => x.ReorderPointId == point.Id);
    }

    // Xóa = quay về ngưỡng cấp trên / mặc định hệ thống
    public async Task DeleteReorderPointAsync(int id, CancellationToken ct = default)
    {
        var point = await db.Set<StockReorderPoint>().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Không tìm thấy ngưỡng tồn.");
        await EnsureCanSetAsync(point.WarehouseId, ct);
        db.Remove(point);
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureCanSetAsync(int? warehouseId, CancellationToken ct)
    {
        if (IsAdmin)
            return;
        if (warehouseId == null)
            throw new ForbiddenException("Ngưỡng áp cho mọi kho do Admin đặt.");
        await operators.EnsureCanOperateAsync(warehouseId.Value, ct);
    }

    public async Task<List<LowStockItemDto>> GetLowStockAsync(int? warehouseId, CancellationToken ct = default)
    {
        IReadOnlyCollection<int>? scope = null;
        if (!IsAdmin)
            scope = (await operators.OperableWarehouseIdsAsync(ct)).ToList();
        if (warehouseId is { } id)
        {
            if (scope != null && !scope.Contains(id))
                throw new ForbiddenException("Bạn không phụ trách kho này.");
            scope = [id];
        }
        return await LowStockForAsync(scope, null, ct);
    }

    public async Task<List<LowStockItemDto>> LowStockForAsync(IReadOnlyCollection<int>? warehouseIds, int? fixedThreshold = null, CancellationToken ct = default)
    {
        var systemDefault = await settings.GetIntAsync(BusinessSettingKeys.InventoryDefaultReorderPoint, ct);
        // Chỉ hàng đang bán ở kho đang hoạt động (hàng ngừng bán sắp hết không cần nhập thêm)
        var stocks = await db.Set<Stock>().AsNoTracking()
            .Where(x => (warehouseIds == null || warehouseIds.Contains(x.WarehouseID)) && x.Warehouse.IsActive
                && x.ProductVariants.IsActive && x.ProductVariants.Product.IsActive)
            .Select(x => new { x.WarehouseID, x.Warehouse.WarehouseName, x.ProductVariantID, x.ProductVariants.ProductID, x.ProductVariants.SKU,
                Name = x.ProductVariants.Product.ProductName, x.OnHand, x.ReservedQuantity })
            .ToListAsync(ct);
        var points = fixedThreshold == null ? await db.Set<StockReorderPoint>().AsNoTracking().ToListAsync(ct) : [];
        // Ngưỡng đặt riêng cho (kho, variant) mà kho chưa từng có dòng tồn → coi như còn 0 (kho cần mặt hàng này)
        var explicitMissing = points.Where(p => p.WarehouseId is { } w && p.ProductVariantId is { } v && p.MinQuantity > 0
                && (warehouseIds == null || warehouseIds.Contains(w)) && !stocks.Any(x => x.WarehouseID == w && x.ProductVariantID == v))
            .Select(p => (Warehouse: p.WarehouseId!.Value, Variant: p.ProductVariantId!.Value)).ToList();
        if (explicitMissing.Count > 0)
        {
            var missingVariantIds = explicitMissing.Select(x => x.Variant).Distinct().ToList();
            var missingWarehouseIds = explicitMissing.Select(x => x.Warehouse).Distinct().ToList();
            // 1f: ngưỡng của món làm khi gọi là ngưỡng PHẦN (LowPortionAlerts), không phải hàng tồn còn 0
            var variantRows = await db.Set<ProductVariants>().AsNoTracking().Where(x => missingVariantIds.Contains(x.Id) && x.IsActive && x.Product.IsActive
                    && x.Product.StockTracking == ProductStockTracking.Stocked)
                .Select(x => new { x.Id, x.ProductID, x.SKU, Name = x.Product.ProductName }).ToDictionaryAsync(x => x.Id, ct);
            var warehouseRows = await db.Set<Warehouse>().AsNoTracking().Where(x => missingWarehouseIds.Contains(x.Id) && x.IsActive)
                .ToDictionaryAsync(x => x.Id, x => x.WarehouseName, ct);
            stocks.AddRange(explicitMissing.Where(m => variantRows.ContainsKey(m.Variant) && warehouseRows.ContainsKey(m.Warehouse)).Select(m => new
            {
                WarehouseID = m.Warehouse, WarehouseName = warehouseRows[m.Warehouse], ProductVariantID = m.Variant, variantRows[m.Variant].ProductID,
                variantRows[m.Variant].SKU, variantRows[m.Variant].Name, OnHand = 0, ReservedQuantity = 0
            }));
        }
        var low = stocks.Select(x => (x, rule: fixedThreshold is { } t ? (Min: t, Source: "Query")
                : ReorderPointRules.Resolve(x.WarehouseID, x.ProductVariantID, x.ProductID, points, systemDefault)))
            .Where(t => fixedThreshold != null ? t.x.OnHand - t.x.ReservedQuantity <= t.rule.Min : ReorderPointRules.IsLow(t.x.OnHand - t.x.ReservedQuantity, t.rule.Min))
            .ToList();
        if (low.Count == 0)
            return [];
        var lowWarehouses = low.Select(t => t.x.WarehouseID).Distinct().ToList();
        // Đang về: PO mở + điều chuyển đã duyệt / đang chuyển tới kho
        var incomingPo = await db.Set<PurchaseOrderLine>().AsNoTracking()
            .Where(l => lowWarehouses.Contains(l.PurchaseOrder.WarehouseId)
                && (l.PurchaseOrder.Status == PurchaseOrderStatus.Issued || l.PurchaseOrder.Status == PurchaseOrderStatus.PartiallyReceived))
            .Select(l => new { l.PurchaseOrder.WarehouseId, l.ProductVariantId, Qty = l.OrderedQty - l.ReceivedQty - l.RejectedQty }).ToListAsync(ct);
        var incomingTransfer = await db.Set<StockTransferLine>().AsNoTracking()
            .Join(db.Set<StockTransfer>().Where(t => lowWarehouses.Contains(t.ToWarehouseId)
                && (t.Status == StockTransferStatus.Approved || t.Status == StockTransferStatus.Shipped || t.Status == StockTransferStatus.Discrepancy)),
                l => l.StockTransferId, t => t.Id, (l, t) => new { t.ToWarehouseId, t.Status, l.ProductVariantId, l.Quantity, l.ShippedQuantity, l.ReceivedQuantity, l.LostQuantity })
            .ToListAsync(ct);
        return low.Select(t => new LowStockItemDto
        {
            WarehouseId = t.x.WarehouseID, WarehouseName = t.x.WarehouseName, ProductVariantId = t.x.ProductVariantID, Sku = t.x.SKU, ProductName = t.x.Name,
            OnHand = t.x.OnHand, Reserved = t.x.ReservedQuantity, Available = t.x.OnHand - t.x.ReservedQuantity, MinQuantity = t.rule.Min, MinSource = t.rule.Source,
            IncomingQuantity = incomingPo.Where(p => p.WarehouseId == t.x.WarehouseID && p.ProductVariantId == t.x.ProductVariantID).Sum(p => Math.Max(0, p.Qty))
                + incomingTransfer.Where(p => p.ToWarehouseId == t.x.WarehouseID && p.ProductVariantId == t.x.ProductVariantID)
                    .Sum(p => p.Status == StockTransferStatus.Approved ? p.Quantity : Math.Max(0, p.ShippedQuantity - p.ReceivedQuantity - p.LostQuantity))
        }).OrderBy(x => x.Available).ThenBy(x => x.ProductVariantId).ToList();
    }

    public async Task<LowStockAlertSettingDto> GetMyAlertSettingAsync(CancellationToken ct = default) => new()
    {
        Enabled = await db.Set<LowStockAlertPreference>().Where(x => x.UserId == currentUser.UserId).Select(x => (bool?)x.Enabled).SingleOrDefaultAsync(ct) ?? true,
        SystemEnabled = await settings.GetIntAsync(BusinessSettingKeys.InventoryLowStockAlertsEnabled, ct) == 1
    };

    public async Task<LowStockAlertSettingDto> SetMyAlertSettingAsync(bool enabled, CancellationToken ct = default)
    {
        var pref = await db.Set<LowStockAlertPreference>().SingleOrDefaultAsync(x => x.UserId == currentUser.UserId, ct);
        if (pref == null)
            db.Add(pref = new LowStockAlertPreference { UserId = currentUser.UserId });
        (pref.Enabled, pref.UpdatedAt) = (enabled, timeProvider.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return await GetMyAlertSettingAsync(ct);
    }

    public async Task<int> SendDailyAlertsAsync(CancellationToken ct = default)
    {
        if (await settings.GetIntAsync(BusinessSettingKeys.InventoryLowStockAlertsEnabled, ct) != 1)
            return 0;
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var sentToday = await db.Set<LowStockAlertLog>().AsNoTracking().Where(x => x.Day == today).Select(x => x.WarehouseId).ToListAsync(ct);
        var sent = 0;
        foreach (var group in (await LowStockForAsync(null, null, ct)).GroupBy(x => x.WarehouseId).Where(g => !sentToday.Contains(g.Key)))
        {
            db.Add(new LowStockAlertLog { WarehouseId = group.Key, Day = today, ItemCount = group.Count(), SentAt = timeProvider.GetUtcNow().UtcDateTime });
            outbox.Add(new LowStockDetected(group.Key, group.Count(), today));
            try
            {
                await db.SaveChangesAsync(ct);
                sent++;
            }
            catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
            {
                db.ChangeTracker.Clear();   // instance khác vừa nhắc kho này hôm nay
            }
        }
        return sent;
    }
}

// Lõi T9: hàng dưới ngưỡng → gợi ý bổ sung tới mức gấp đôi ngưỡng (trừ hàng đang về)
public sealed class LowStockSuggestionSource(IStockLevelService levels) : IReplenishmentSuggestionSource
{
    public async Task<List<ReplenishmentSuggestionDto>> SuggestAsync(int warehouseId, CancellationToken ct = default) =>
        (await levels.LowStockForAsync([warehouseId], null, ct))
            .Select(x => new ReplenishmentSuggestionDto
            {
                WarehouseId = warehouseId, ProductVariantId = x.ProductVariantId, Reason = x.Available <= 0 ? ReplenishmentReason.OutOfStock : ReplenishmentReason.LowStock,
                SuggestedQuantity = Math.Max(0, x.MinQuantity * 2 - x.Available - x.IncomingQuantity),
                Detail = $"Còn bán được {x.Available}, ngưỡng {x.MinQuantity}, đang về {x.IncomingQuantity}"
            })
            .Where(x => x.SuggestedQuantity > 0).ToList();
}

// Nhắc hàng chạm ngưỡng (người phụ trách kho + Admin), bỏ người đã tắt cảnh báo cho mình
public sealed class StockNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients, IStockOperators operators, StoreDbContext db)
    : IDomainEventHandler<LowStockDetected>, IDomainEventHandler<StockTransferChanged>, IDomainEventHandler<ReplenishmentChanged>
{
    private const string Rule = nameof(StockNotificationRule);

    public async Task HandleAsync(LowStockDetected e, CancellationToken cancellationToken)
    {
        var users = (await operators.UserIdsAsync([e.WarehouseId], cancellationToken)).Union(await recipients.AdminsAsync(cancellationToken)).ToList();
        var muted = await db.Set<LowStockAlertPreference>().Where(x => users.Contains(x.UserId) && !x.Enabled).Select(x => x.UserId).ToListAsync(cancellationToken);
        var name = await db.Set<Warehouse>().Where(x => x.Id == e.WarehouseId).Select(x => x.WarehouseName).SingleOrDefaultAsync(cancellationToken);
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "low-stock"), NotificationTypes.LowStockAlert, "Hàng sắp hết",
            $"{name}: {e.ItemCount} sản phẩm đã chạm ngưỡng tồn tối thiểu.",
            users.Except(muted).ToList(), new { entityType = "warehouse", entityId = e.WarehouseId, link = $"/inventory/low-stock?warehouseId={e.WarehouseId}" }), cancellationToken);
    }

    public async Task HandleAsync(StockTransferChanged e, CancellationToken cancellationToken)
    {
        var transfer = await db.Set<StockTransfer>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == e.TransferId, cancellationToken);
        if (transfer == null)
            return;
        var code = StockTransferRules.Code(transfer.Id);
        var (title, users) = e.Action switch
        {
            StockTransferAction.Requested => ($"Đề xuất điều chuyển {code} cần duyệt", await recipients.AdminsAsync(cancellationToken)),
            StockTransferAction.Approved => ($"Điều chuyển {code} đã duyệt: chuẩn bị xuất hàng", await operators.UserIdsAsync([transfer.FromWarehouseId], cancellationToken)),
            StockTransferAction.Shipped => ($"Điều chuyển {code} đã xuất: chuẩn bị nhận hàng", await operators.UserIdsAsync([transfer.ToWarehouseId], cancellationToken)),
            StockTransferAction.Rejected or StockTransferAction.Cancelled or StockTransferAction.Completed =>
                ($"Điều chuyển {code}: {transfer.Status}", [transfer.RequestedByUserId]),
            StockTransferAction.Received when transfer.Status == StockTransferStatus.Discrepancy =>
                ($"Điều chuyển {code} nhận thiếu: cần xử lý", await recipients.AdminsAsync(cancellationToken)),
            StockTransferAction.CarrierDelivered => ($"Điều chuyển {code}: hãng vận chuyển đã giao tới, kiểm và nhận hàng",
                await operators.UserIdsAsync([transfer.ToWarehouseId], cancellationToken)),
            StockTransferAction.CarrierProblem => ($"Điều chuyển {code}: hãng vận chuyển báo sự cố",
                (await recipients.AdminsAsync(cancellationToken)).Union(await operators.UserIdsAsync([transfer.FromWarehouseId], cancellationToken)).ToList()),
            _ => ("", new List<int>())
        };
        if (users.Count == 0)
            return;
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "transfer"), NotificationTypes.StockTransferUpdated, title,
            $"Phiếu {code}: kho #{transfer.FromWarehouseId} → kho #{transfer.ToWarehouseId}.", users,
            new { entityType = "stockTransfer", entityId = transfer.Id, link = $"/inventory/transfers/{transfer.Id}" }), cancellationToken);
    }

    public async Task HandleAsync(ReplenishmentChanged e, CancellationToken cancellationToken)
    {
        var request = await db.Set<ReplenishmentRequest>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == e.RequestId, cancellationToken);
        if (request == null)
            return;
        var users = e.Status == ReplenishmentStatus.Submitted ? await recipients.AdminsAsync(cancellationToken) : [request.RequestedByUserId];
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "replenishment"), NotificationTypes.ReplenishmentUpdated,
            e.Status == ReplenishmentStatus.Submitted ? $"Yêu cầu bổ sung hàng #{request.Id} cần duyệt" : $"Yêu cầu bổ sung hàng #{request.Id}: {e.Status}",
            request.DecisionNote ?? request.Note ?? "", users,
            new { entityType = "replenishment", entityId = request.Id, link = $"/inventory/replenishment/{request.Id}" }), cancellationToken);
    }
}

// Mỗi giờ: nhắc hàng chạm ngưỡng (mỗi kho tối đa 1 lần / ngày)
public sealed class LowStockAlertWorker(IServiceScopeFactory scopes, ILogger<LowStockAlertWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var sent = await scope.ServiceProvider.GetRequiredService<IStockLevelService>().SendDailyAlertsAsync(stoppingToken);
                if (sent > 0)
                    logger.LogInformation("Cảnh báo tồn kho: đã nhắc {Count} kho.", sent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Cảnh báo tồn kho thất bại.");
            }
        }
    }
}
