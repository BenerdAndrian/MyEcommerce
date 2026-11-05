using ef;
using es;
using Microsoft.EntityFrameworkCore;

// s15v điều chuyển kho (design/stock-transfers.md). Service điều phối: tải → luật (StockTransferRules) → tồn kho qua
// IInventoryService → lưu + lịch sử + sự kiện (outbox) trong MỘT transaction mỗi thao tác.
public interface IStockTransferService
{
    Task<StockTransferDto> CreateAsync(StockTransferCreateDto dto, CancellationToken ct = default);
    Task<List<StockTransferDto>> QueryAsync(StockTransferQueryDto query, CancellationToken ct = default);
    Task<StockTransferDto> GetAsync(int id, CancellationToken ct = default);
    Task<StockTransferDto> ApproveAsync(int id, StockTransferNoteDto dto, CancellationToken ct = default);
    Task<StockTransferDto> RejectAsync(int id, StockTransferNoteDto dto, CancellationToken ct = default);
    Task<StockTransferDto> CancelAsync(int id, StockTransferNoteDto dto, CancellationToken ct = default);
    Task<StockTransferDto> ShipAsync(int id, StockTransferShipDto dto, CancellationToken ct = default);
    Task<StockTransferDto> ReceiveAsync(int id, StockTransferReceiveDto dto, CancellationToken ct = default);
    Task<StockTransferDto> ResolveAsync(int id, StockTransferResolveDto dto, CancellationToken ct = default);
    // Hãng vận chuyển báo đã lấy hàng (tracking) mà kho đi chưa bấm xuất → hệ thống ghi xuất đủ số đã duyệt
    Task MarkShippedByCarrierAsync(int id, DateTime at, CancellationToken ct = default);
}

public sealed class StockTransferService(
    StoreDbContext db,
    IInventoryService inventory,
    IStockOperators operators,
    ICurrentUserService currentUser,
    IDomainEventOutbox outbox,
    TimeProvider timeProvider) : IStockTransferService
{
    private const string AdminRole = "Admin";
    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;
    private bool IsAdmin => currentUser.IsInRole(AdminRole);

    // T1: Admin, hoặc người phụ trách kho đi / kho đến (nhân viên kho, quản lý cửa hàng của kho đó)
    public async Task<StockTransferDto> CreateAsync(StockTransferCreateDto dto, CancellationToken ct = default)
    {
        StockTransferRules.EnsureWarehouses(dto.FromWarehouseId, dto.ToWarehouseId);
        var lines = StockTransferRules.Lines(dto.Lines);
        if (!IsAdmin && !await operators.CanOperateAsync(dto.FromWarehouseId, ct) && !await operators.CanOperateAsync(dto.ToWarehouseId, ct))
            throw new ForbiddenException("Bạn chỉ đề xuất điều chuyển đi / về kho mình phụ trách.");
        var warehouses = await db.Set<Warehouse>().AsNoTracking().Where(x => x.Id == dto.FromWarehouseId || x.Id == dto.ToWarehouseId).ToListAsync(ct);
        if (warehouses.Count != 2)
            throw new NotFoundException("Không tìm thấy kho.");
        if (warehouses.Any(x => !x.IsActive))
            throw new BadRequestException("Kho đã ngừng hoạt động.");
        var variantIds = lines.Select(x => x.ProductVariantId).ToList();
        if (await db.Set<ProductVariants>().CountAsync(x => variantIds.Contains(x.Id), ct) != variantIds.Count)
            throw new NotFoundException("Không tìm thấy sản phẩm.");
        if (dto.ReplenishmentRequestId is { } requestId)
            await EnsureReplenishmentAsync(requestId, dto.ToWarehouseId, ct);
        var now = Now;
        var transfer = new StockTransfer
        {
            FromWarehouseId = dto.FromWarehouseId, ToWarehouseId = dto.ToWarehouseId, Status = StockTransferStatus.Requested,
            Reason = StockTransferRules.Note(dto.Reason, false, "Lý do"), ReplenishmentRequestId = dto.ReplenishmentRequestId,
            RequestedByUserId = currentUser.UserId, RequestedAt = now, UpdatedAt = now,
            Lines = lines.Select(x => new StockTransferLine { ProductVariantId = x.ProductVariantId, Quantity = x.Quantity, Note = x.Note?.Trim() }).ToList()
        };
        AddEvent(transfer, StockTransferAction.Requested, transfer.Reason, now);
        // ⚙️ Phiếu + sự kiện thông báo cùng một transaction (sự kiện cần id phiếu → lưu 2 lần)
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Add(transfer);
        await db.SaveChangesAsync(ct);
        outbox.Add(new StockTransferChanged(transfer.Id, StockTransferAction.Requested));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetDtoAsync(transfer.Id, ct);
    }

    public async Task<List<StockTransferDto>> QueryAsync(StockTransferQueryDto query, CancellationToken ct = default)
    {
        var q = db.Set<StockTransfer>().AsNoTracking();
        if (!IsAdmin)
        {
            var mine = await operators.OperableWarehouseIdsAsync(ct);
            q = q.Where(x => mine.Contains(x.FromWarehouseId) || mine.Contains(x.ToWarehouseId));
        }
        if (query.Status is { } status)
            q = q.Where(x => x.Status == status);
        if (query.WarehouseId is { } warehouseId)
            q = q.Where(x => x.FromWarehouseId == warehouseId || x.ToWarehouseId == warehouseId);
        if (query.ReplenishmentRequestId is { } requestId)
            q = q.Where(x => x.ReplenishmentRequestId == requestId);
        var ids = await q.OrderByDescending(x => x.Id).Take(Math.Clamp(query.Take, 1, 200)).Select(x => x.Id).ToListAsync(ct);
        var result = new List<StockTransferDto>();
        foreach (var id in ids)
            result.Add(await GetDtoAsync(id, ct));
        return result;
    }

    public async Task<StockTransferDto> GetAsync(int id, CancellationToken ct = default)
    {
        var transfer = await db.Set<StockTransfer>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Không tìm thấy phiếu điều chuyển.");
        var canFrom = await operators.CanOperateAsync(transfer.FromWarehouseId, ct);
        var canTo = await operators.CanOperateAsync(transfer.ToWarehouseId, ct);
        if (!IsAdmin && !canFrom && !canTo)
            throw new NotFoundException("Không tìm thấy phiếu điều chuyển.");
        var dto = await GetDtoAsync(id, ct);
        // Màn chi tiết hiện nút xuất / nhận / vận đơn theo cùng luật backend dùng khi thao tác (Admin không tự vận hành kho)
        dto.CanOperateFrom = canFrom;
        dto.CanOperateTo = canTo;
        return dto;
    }

    // T2 + T3: chỉ Admin; duyệt = giữ hàng ở kho đi (không đủ hàng bán được → 409, không giữ dòng nào)
    public Task<StockTransferDto> ApproveAsync(int id, StockTransferNoteDto dto, CancellationToken ct = default) =>
        ChangeAsync(id, StockTransferAction.Approved, async (transfer, now) =>
        {
            EnsureAdmin();
            StockTransferRules.EnsureStatus(transfer, StockTransferStatus.Requested);
            foreach (var line in transfer.Lines)
            {
                var stock = await db.Set<Stock>().AsNoTracking().SingleOrDefaultAsync(x => x.ProductVariantID == line.ProductVariantId && x.WarehouseID == transfer.FromWarehouseId, ct);
                if (stock == null || stock.Available < line.Quantity)
                    throw new ConflictException($"Kho đi không đủ hàng cho variant {line.ProductVariantId} (còn bán được {stock?.Available ?? 0}).");
                await inventory.ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = line.ProductVariantId, WarehouseID = transfer.FromWarehouseId, ReservedProductQuantity = line.Quantity });
            }
            (transfer.Status, transfer.ApprovedByUserId, transfer.ApprovedAt) = (StockTransferStatus.Approved, currentUser.UserId, now);
            return StockTransferRules.Note(dto.Note, false, "Ghi chú");
        }, ct);

    public Task<StockTransferDto> RejectAsync(int id, StockTransferNoteDto dto, CancellationToken ct = default) =>
        ChangeAsync(id, StockTransferAction.Rejected, (transfer, now) =>
        {
            EnsureAdmin();
            StockTransferRules.EnsureStatus(transfer, StockTransferStatus.Requested);
            var reason = StockTransferRules.Note(dto.Note, true, "Lý do từ chối");
            (transfer.Status, transfer.CloseReason, transfer.CompletedAt) = (StockTransferStatus.Rejected, reason, now);
            return Task.FromResult(reason);
        }, ct);

    // Người đề xuất / Admin hủy khi chưa duyệt; Admin hủy phiếu đã duyệt chưa xuất → nhả hàng giữ
    public Task<StockTransferDto> CancelAsync(int id, StockTransferNoteDto dto, CancellationToken ct = default) =>
        ChangeAsync(id, StockTransferAction.Cancelled, async (transfer, now) =>
        {
            StockTransferRules.EnsureStatus(transfer, StockTransferStatus.Requested, StockTransferStatus.Approved);
            TransferShippingRules.EnsureNoActiveLabel(await ShipmentAsync(transfer.Id, ct));
            if (!IsAdmin && (transfer.Status != StockTransferStatus.Requested || transfer.RequestedByUserId != currentUser.UserId))
                throw new ForbiddenException("Chỉ người đề xuất hủy được phiếu chưa duyệt; phiếu đã duyệt do Admin hủy.");
            var reason = StockTransferRules.Note(dto.Note, true, "Lý do hủy");
            if (transfer.Status == StockTransferStatus.Approved)
                foreach (var line in transfer.Lines)
                    await inventory.ReleaseStockAsync(new ReleaseInventoryDto { ProductVariantID = line.ProductVariantId, WarehouseID = transfer.FromWarehouseId, ReleasedProductQuantity = line.Quantity });
            (transfer.Status, transfer.CloseReason, transfer.CompletedAt) = (StockTransferStatus.Cancelled, reason, now);
            return reason;
        }, ct);

    // Kho đi xuất (T4 nội bộ): trừ phần đã giữ; xuất ít hơn số duyệt → nhả phần còn lại
    public Task<StockTransferDto> ShipAsync(int id, StockTransferShipDto dto, CancellationToken ct = default) =>
        ChangeAsync(id, StockTransferAction.Shipped, async (transfer, now) =>
        {
            StockTransferRules.EnsureStatus(transfer, StockTransferStatus.Approved);
            await operators.EnsureCanOperateAsync(transfer.FromWarehouseId, ct);
            return await ShipCoreAsync(transfer, dto, now, ct);
        }, ct);

    public async Task MarkShippedByCarrierAsync(int id, DateTime at, CancellationToken ct = default)
    {
        var status = await db.Set<StockTransfer>().Where(x => x.Id == id).Select(x => (StockTransferStatus?)x.Status).SingleOrDefaultAsync(ct);
        if (status != StockTransferStatus.Approved)
            return;
        await ChangeAsync(id, StockTransferAction.Shipped, async (transfer, now) =>
        {
            StockTransferRules.EnsureStatus(transfer, StockTransferStatus.Approved);
            await ShipCoreAsync(transfer, new StockTransferShipDto(), now, ct);
            transfer.ShippedAt = at;
            return "Hãng vận chuyển đã lấy hàng (tự ghi xuất theo tracking)";
        }, ct, systemActor: true);
    }

    // Xuất kho đi: trừ phần đã giữ; xuất ít hơn số duyệt → nhả phần còn lại (qua hãng: phải xuất đủ, label khai đủ hàng)
    private async Task<string?> ShipCoreAsync(StockTransfer transfer, StockTransferShipDto dto, DateTime now, CancellationToken ct)
    {
        var mode = TransferShippingRules.ModeForShip(await ShipmentAsync(transfer.Id, ct));
        var wanted = dto.Lines?.ToDictionary(x => x.ProductVariantId, x => x.Quantity);
        if (wanted != null && wanted.Keys.Except(transfer.Lines.Select(x => x.ProductVariantId)).Any())
            throw new BadRequestException("Sản phẩm không có trong phiếu điều chuyển.");
        var code = StockTransferRules.Code(transfer.Id);
        foreach (var line in transfer.Lines)
        {
            var quantity = wanted == null ? line.Quantity : wanted.GetValueOrDefault(line.ProductVariantId);
            if (quantity < 0 || quantity > line.Quantity)
                throw new BadRequestException($"Số xuất của variant {line.ProductVariantId} phải từ 0 tới {line.Quantity}.");
            if (quantity > 0)
                await inventory.TransferOutAsync(line.ProductVariantId, transfer.FromWarehouseId, quantity, transfer.Id, $"Xuất điều chuyển {code}");
            if (quantity < line.Quantity)
                await inventory.ReleaseStockAsync(new ReleaseInventoryDto { ProductVariantID = line.ProductVariantId, WarehouseID = transfer.FromWarehouseId, ReleasedProductQuantity = line.Quantity - quantity });
            line.ShippedQuantity = quantity;
        }
        if (transfer.Lines.All(x => x.ShippedQuantity == 0))
            throw new BadRequestException("Chưa xuất sản phẩm nào: hủy phiếu thay vì xuất 0.");
        if (mode == TransferShippingMode.Carrier && transfer.Lines.Any(x => x.ShippedQuantity != x.Quantity))
            throw new BadRequestException("Đi bằng hãng vận chuyển: xuất đủ số trên label (hủy label để xuất ít hơn).");
        (transfer.Status, transfer.ShippedAt, transfer.ShippingMode) = (StockTransferStatus.Shipped, now, mode);
        var shippingNote = dto.ShippingNote?.Trim();
        if (shippingNote?.Length > 300)
            throw new BadRequestException("Thông tin vận chuyển tối đa 300 ký tự.");
        transfer.ShippingNote = string.IsNullOrEmpty(shippingNote) ? null : shippingNote;
        return transfer.ShippingNote;
    }

    private Task<StockTransferShipment?> ShipmentAsync(int transferId, CancellationToken ct) =>
        db.Set<StockTransferShipment>().AsNoTracking().SingleOrDefaultAsync(x => x.StockTransferId == transferId, ct);

    // Kho đến nhận theo số thực tế (nhiều lần được); Final = hàng tới chỉ có vậy → còn thiếu thì Discrepancy (T5)
    public Task<StockTransferDto> ReceiveAsync(int id, StockTransferReceiveDto dto, CancellationToken ct = default) =>
        ChangeAsync(id, StockTransferAction.Received, async (transfer, now) =>
        {
            StockTransferRules.EnsureStatus(transfer, StockTransferStatus.Shipped, StockTransferStatus.Discrepancy);
            await operators.EnsureCanOperateAsync(transfer.ToWarehouseId, ct);
            var code = StockTransferRules.Code(transfer.Id);
            foreach (var input in dto.Lines)
            {
                var line = transfer.Lines.SingleOrDefault(x => x.ProductVariantId == input.ProductVariantId)
                    ?? throw new BadRequestException("Sản phẩm không có trong phiếu điều chuyển.");
                if (input.Quantity < 0 || input.Quantity > StockTransferRules.InTransit(line))
                    throw new BadRequestException($"Số nhận của variant {line.ProductVariantId} phải từ 0 tới {StockTransferRules.InTransit(line)} (đang chuyển).");
                if (input.Quantity == 0)
                    continue;
                await inventory.TransferInAsync(line.ProductVariantId, transfer.ToWarehouseId, input.Quantity, transfer.Id, $"Nhận điều chuyển {code}");
                line.ReceivedQuantity += input.Quantity;
            }
            Settle(transfer, dto.Final, now);
            return StockTransferRules.Note(dto.Note, false, "Ghi chú");
        }, ct);

    // Admin chốt phần thiếu: mất / hỏng khi chuyển (đã rời kho đi, không cộng vào kho nào)
    public Task<StockTransferDto> ResolveAsync(int id, StockTransferResolveDto dto, CancellationToken ct = default) =>
        ChangeAsync(id, StockTransferAction.DiscrepancyResolved, (transfer, now) =>
        {
            EnsureAdmin();
            StockTransferRules.EnsureStatus(transfer, StockTransferStatus.Shipped, StockTransferStatus.Discrepancy);
            var reason = StockTransferRules.Note(dto.Reason, true, "Lý do (mất / hỏng)");
            foreach (var input in dto.Lines)
            {
                var line = transfer.Lines.SingleOrDefault(x => x.ProductVariantId == input.ProductVariantId)
                    ?? throw new BadRequestException("Sản phẩm không có trong phiếu điều chuyển.");
                if (input.LostQuantity <= 0 || input.LostQuantity > StockTransferRules.InTransit(line))
                    throw new BadRequestException($"Số mất / hỏng của variant {line.ProductVariantId} phải từ 1 tới {StockTransferRules.InTransit(line)}.");
                line.LostQuantity += input.LostQuantity;
            }
            Settle(transfer, final: true, now);
            return Task.FromResult(reason);
        }, ct);

    // Đủ hết → Completed; chốt mà còn thiếu → Discrepancy; chưa chốt → vẫn Shipped
    private void Settle(StockTransfer transfer, bool final, DateTime now)
    {
        if (StockTransferRules.AllAccounted(transfer.Lines))
        {
            (transfer.Status, transfer.CompletedAt) = (StockTransferStatus.Completed, now);
            AddEvent(transfer, StockTransferAction.Completed, null, now);
        }
        else if (final)
            transfer.Status = StockTransferStatus.Discrepancy;
    }

    // Một thao tác = một transaction: tải (tracking) → thay đổi → lịch sử → sự kiện → lưu. ⚙️ Status là concurrency token:
    // hai người cùng duyệt / xuất → bên sau DbUpdateConcurrencyException → 409, rollback cả phần giữ / xuất hàng
    private async Task<StockTransferDto> ChangeAsync(int id, StockTransferAction action, Func<StockTransfer, DateTime, Task<string?>> change, CancellationToken ct,
        bool systemActor = false)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var transfer = await db.Set<StockTransfer>().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Không tìm thấy phiếu điều chuyển.");
            var now = Now;
            var note = await change(transfer, now);
            transfer.UpdatedAt = now;
            AddEvent(transfer, action, note, now, systemActor);
            outbox.Add(new StockTransferChanged(transfer.Id, transfer.Status == StockTransferStatus.Completed ? StockTransferAction.Completed : action));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new ConflictException("Phiếu điều chuyển / tồn kho vừa thay đổi, vui lòng tải lại.");
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw;
        }
        return await GetDtoAsync(id, ct);
    }

    // userId 0 = hệ thống (tracking của hãng)
    private void AddEvent(StockTransfer transfer, StockTransferAction action, string? note, DateTime now, bool systemActor = false) =>
        transfer.Events.Add(new StockTransferEvent { Action = action, UserId = systemActor ? 0 : currentUser.UserId, At = now, Note = note });

    private void EnsureAdmin()
    {
        if (!IsAdmin)
            throw new ForbiddenException("Chỉ Admin duyệt / từ chối / xử lý phiếu điều chuyển.");
    }

    private async Task EnsureReplenishmentAsync(int requestId, int warehouseId, CancellationToken ct)
    {
        var request = await db.Set<ReplenishmentRequest>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == requestId, ct)
            ?? throw new NotFoundException("Không tìm thấy yêu cầu bổ sung hàng.");
        ReplenishmentRules.EnsureFulfillable(request, warehouseId);
    }

    private async Task<StockTransferDto> GetDtoAsync(int id, CancellationToken ct)
    {
        var x = await db.Set<StockTransfer>().AsNoTracking().Include(t => t.Lines).Include(t => t.Events).SingleAsync(t => t.Id == id, ct);
        var warehouseNames = await db.Set<Warehouse>().AsNoTracking().Where(w => w.Id == x.FromWarehouseId || w.Id == x.ToWarehouseId)
            .ToDictionaryAsync(w => w.Id, w => w.WarehouseName, ct);
        var variantIds = x.Lines.Select(l => l.ProductVariantId).ToList();
        var variants = await db.Set<ProductVariants>().AsNoTracking().Where(v => variantIds.Contains(v.Id))
            .Select(v => new { v.Id, v.SKU, Name = v.Product.ProductName }).ToDictionaryAsync(v => v.Id, ct);
        var userIds = x.Events.Select(e => e.UserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.UserName, ct);
        return new StockTransferDto
        {
            TransferId = x.Id, Code = StockTransferRules.Code(x.Id),
            FromWarehouseId = x.FromWarehouseId, FromWarehouseName = warehouseNames.GetValueOrDefault(x.FromWarehouseId, ""),
            ToWarehouseId = x.ToWarehouseId, ToWarehouseName = warehouseNames.GetValueOrDefault(x.ToWarehouseId, ""),
            Status = x.Status, Reason = x.Reason, ReplenishmentRequestId = x.ReplenishmentRequestId, RequestedAt = x.RequestedAt,
            ApprovedAt = x.ApprovedAt, ShippedAt = x.ShippedAt, ShippingNote = x.ShippingNote, ShippingMode = x.ShippingMode, CompletedAt = x.CompletedAt, CloseReason = x.CloseReason,
            Lines = x.Lines.OrderBy(l => l.Id).Select(l => new StockTransferLineDto
            {
                ProductVariantId = l.ProductVariantId, Sku = variants.GetValueOrDefault(l.ProductVariantId)?.SKU ?? "",
                ProductName = variants.GetValueOrDefault(l.ProductVariantId)?.Name ?? "", Quantity = l.Quantity, ShippedQuantity = l.ShippedQuantity,
                ReceivedQuantity = l.ReceivedQuantity, LostQuantity = l.LostQuantity, InTransitQuantity = StockTransferRules.InTransit(l), Note = l.Note
            }).ToList(),
            Events = x.Events.OrderBy(e => e.Id).Select(e => new StockTransferEventDto
            {
                Action = e.Action, UserId = e.UserId, UserName = users.GetValueOrDefault(e.UserId, ""), At = e.At, Note = e.Note
            }).ToList()
        };
    }
}
