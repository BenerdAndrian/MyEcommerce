using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public interface IStocktakeService
{
    // KK1: lập phiếu cho một kho → phiếu đang đếm (đếm mù)
    Task<StocktakeDto> CreateAsync(CreateStocktakeDto dto, CancellationToken ct = default);
    Task<StocktakeDto> GetAsync(int id, CancellationToken ct = default);
    Task<List<StocktakeDto>> ListAsync(int warehouseId, StocktakeStatus? status, CancellationToken ct = default);
    // KK2 + KK3: nhập / sửa số đếm (chụp sổ lúc nhập từng dòng); hàng chưa có trong phiếu → thêm dòng
    Task<StocktakeDto> RecordCountsAsync(int id, RecordStocktakeCountsDto dto, CancellationToken ct = default);
    // Nộp: chốt số đếm, tính giá trị chênh lệch + có cần Admin duyệt (KK4)
    Task<StocktakeDto> SubmitAsync(int id, CancellationToken ct = default);
    // KK5: duyệt → ghi thiếu / thừa vào sổ kho; không duyệt → không ghi gì (đếm lại bằng phiếu mới, KK8)
    Task<StocktakeDto> ApproveAsync(int id, ApproveStocktakeDto dto, CancellationToken ct = default);
    Task<StocktakeDto> RejectAsync(int id, RejectStocktakeDto dto, CancellationToken ct = default);
    Task<StocktakeDto> CancelAsync(int id, CancellationToken ct = default);
    // KK6: hao hụt theo kỳ / kho / hàng
    Task<List<StocktakeVarianceReportRowDto>> VarianceReportAsync(int warehouseId, DateTime? from, DateTime? to, CancellationToken ct = default);
    // 3c (KK7): danh sách "đếm mỗi ca" (Admin), trạng thái phiếu cuối ca, cổng đóng ca (module POS gọi)
    Task<StocktakeShiftProductDto> SetShiftProductAsync(int productId, StocktakeShiftProductDto dto, CancellationToken ct = default);
    Task<List<StocktakeShiftProductDto>> ListShiftProductsAsync(CancellationToken ct = default);
    Task<StocktakeShiftStatusDto> ShiftStatusAsync(int shiftId, CancellationToken ct = default);
    // Công tắc Food.ShiftStocktakeRequired bật + kho có hàng "đếm mỗi ca" mà ca chưa nộp phiếu đếm đủ → 409
    Task EnsureShiftCountedAsync(int shiftId, int warehouseId, CancellationToken ct = default);
}

// Người thao tác kho (nhân viên kho được phân công / quản lý cửa hàng bán từ kho — IStockOperators) lập, đếm, nộp, duyệt;
// Admin mọi kho. Phiếu có chênh lệch vượt ngưỡng chỉ Admin duyệt.
public sealed class StocktakeService(
    StoreDbContext db,
    IInventoryService inventory,
    IStockLotLedger lots,
    IStockOperators operators,
    IWarehouseScope warehouses,
    IStocktakeShiftScope shifts,
    IBusinessSettingsService settings,
    IDomainEventOutbox outbox,
    ICurrentUserService currentUser,
    TimeProvider time) : IStocktakeService
{
    private bool IsAdmin => currentUser.IsInRole("Admin");
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<StocktakeDto> CreateAsync(CreateStocktakeDto dto, CancellationToken ct = default)
    {
        // 3c: phiếu cuối ca → người bán được ở cửa hàng của ca (thu ngân) lập được; kho = kho cửa hàng của ca
        if (dto.ShiftId is { } shiftId)
        {
            var shift = await shifts.ResolveAsync(shiftId, ct);
            if (dto.WarehouseId != 0 && dto.WarehouseId != shift.WarehouseId)
                throw new BadRequestException("Kho không phải kho cửa hàng của ca này.");
            if (!shift.IsOpen)
                throw new ConflictException("Ca đã đóng.");
            dto.WarehouseId = shift.WarehouseId;
        }
        else
            await EnsureCanOperateAsync(dto.WarehouseId, ct);
        var key = dto.IdempotencyKey?.Trim();
        if (string.IsNullOrEmpty(key) || key.Length > StocktakeRules.MaxKeyLength)
            throw new BadRequestException($"Khóa idempotency là bắt buộc (tối đa {StocktakeRules.MaxKeyLength} ký tự).");
        if (await FindIdAsync(dto.WarehouseId, key, ct) is { } existing)
            return await LoadDtoAsync(existing, ct);
        if (!await db.Set<Warehouse>().AnyAsync(x => x.Id == dto.WarehouseId && x.IsActive, ct))
            throw new BadRequestException("Kho không tồn tại hoặc đã tắt.");

        var variantIds = await SelectVariantsAsync(dto, ct);
        if (variantIds.Count == 0)
            throw new BadRequestException("Không có hàng nào để kiểm kê.");
        if (variantIds.Count > StocktakeRules.MaxLines)
            throw new BadRequestException($"Phiếu kiểm kê tối đa {StocktakeRules.MaxLines} hàng — chia theo nhóm.");
        var sheet = new Stocktake
        {
            WarehouseId = dto.WarehouseId, Status = StocktakeStatus.Counting, ShiftId = dto.ShiftId, Note = Trim(dto.Note, 500), IdempotencyKey = key,
            CreatedByUserId = currentUser.UserId, CreatedAt = Now,
            Lines = variantIds.Select(v => new StocktakeLine { WarehouseId = dto.WarehouseId, ProductVariantId = v }).ToList()
        };
        var ownsTransaction = db.Database.CurrentTransaction == null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            // Đóng dòng của phiếu cũ đang chờ duyệt TRƯỚC khi thêm dòng mở mới (unique lọc IsOpen)
            var taken = await TakeOverAsync(dto.WarehouseId, variantIds, null, ct);
            await db.SaveChangesAsync(ct);
            db.Add(sheet);
            await db.SaveChangesAsync(ct);
            foreach (var line in taken)
                line.SupersededByStocktakeId = sheet.Id;
            await db.SaveChangesAsync(ct);
            if (transaction != null)
                await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new ConflictException("Phiếu kiểm kê cũ của hàng này vừa thay đổi, vui lòng thử lại.");
        }
        catch (DbUpdateException ex) when (transaction != null && DbConstraintErrors.IsUniqueViolation(ex))
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            // Cùng khóa gửi song song → trả phiếu bên trước; còn lại: hàng đang nằm trong phiếu mở khác
            if (await FindIdAsync(dto.WarehouseId, key, ct) is { } winner)
                return await LoadDtoAsync(winner, ct);
            throw await OpenElsewhereAsync(dto.WarehouseId, variantIds, ct);
        }
        catch when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw;
        }
        return await LoadDtoAsync(sheet.Id, ct);
    }

    public async Task<StocktakeDto> GetAsync(int id, CancellationToken ct = default)
    {
        var warehouseId = await db.Set<Stocktake>().Where(x => x.Id == id).Select(x => (int?)x.WarehouseId).SingleOrDefaultAsync(ct)
                          ?? throw new NotFoundException("Không tìm thấy phiếu kiểm kê.");
        await EnsureCanViewAsync(warehouseId, ct);
        return await LoadDtoAsync(id, ct);
    }

    public async Task<List<StocktakeDto>> ListAsync(int warehouseId, StocktakeStatus? status, CancellationToken ct = default)
    {
        await EnsureCanViewAsync(warehouseId, ct);
        var sheets = await db.Set<Stocktake>().AsNoTracking().Where(x => x.WarehouseId == warehouseId && (status == null || x.Status == status))
            .OrderByDescending(x => x.Id).Take(200)
            .Select(x => new { Sheet = x, Total = x.Lines.Count, Counted = x.Lines.Count(l => l.CountedQuantity != null) }).ToListAsync(ct);
        return sheets.Select(x => ToDto(x.Sheet, x.Total, x.Counted)).ToList();
    }

    public async Task<StocktakeDto> RecordCountsAsync(int id, RecordStocktakeCountsDto dto, CancellationToken ct = default)
    {
        var counts = dto.Lines ?? [];
        if (StocktakeRules.ValidateCounts(counts) is { } error)
            throw new BadRequestException(error);
        var sheet = await LoadTrackedAsync(id, ct);
        await EnsureCanCountAsync(sheet, ct);
        EnsureStatus(sheet, StocktakeStatus.Counting, "Phiếu không còn ở bước đếm.");

        var newIds = counts.Select(x => x.ProductVariantId).Except(sheet.Lines.Select(x => x.ProductVariantId)).ToList();
        if (newIds.Count > 0)
        {
            if (sheet.Lines.Count + newIds.Count > StocktakeRules.MaxLines)
                throw new BadRequestException($"Phiếu kiểm kê tối đa {StocktakeRules.MaxLines} hàng.");
            var stocked = await StockedVariants(newIds).ToListAsync(ct);
            if (stocked.Count != newIds.Count)
                throw new BadRequestException("Có hàng không tồn tại hoặc không có tồn riêng (món làm khi gọi / không theo dõi tồn).");
        }
        var ownsTransaction = db.Database.CurrentTransaction == null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            if (newIds.Count > 0)
            {
                // Hàng mới thêm: đóng dòng phiếu cũ chờ duyệt trước, rồi mới thêm dòng mở (unique lọc IsOpen)
                foreach (var taken in await TakeOverAsync(sheet.WarehouseId, newIds, sheet.Id, ct))
                    taken.SupersededByStocktakeId = sheet.Id;
                await db.SaveChangesAsync(ct);
                sheet.Lines.AddRange(newIds.Select(v => new StocktakeLine { WarehouseId = sheet.WarehouseId, ProductVariantId = v }));
            }
            var ids = counts.Select(x => x.ProductVariantId).ToList();
            var book = await db.Stocks.AsNoTracking().Where(x => x.WarehouseID == sheet.WarehouseId && ids.Contains(x.ProductVariantID))
                .ToDictionaryAsync(x => x.ProductVariantID, x => x.OnHand, ct);
            var byLot = counts.Where(x => x.Lots != null).Select(x => x.ProductVariantId).ToList();
            var tracked = await lots.ExpiryTrackedAsync(byLot);
            if (byLot.FirstOrDefault(x => !tracked.Contains(x)) is var untracked and > 0)
                throw new BadRequestException($"{string.Join(", ", await SkusAsync([untracked], ct))}: không theo lô, đếm theo tổng số.");
            var now = Now;
            foreach (var count in counts)
            {
                var line = sheet.Lines.Single(x => x.ProductVariantId == count.ProductVariantId);
                line.Lots.Clear();
                var counted = count.CountedQuantity;
                if (count.Lots != null)
                {
                    // 3b-2: sổ từng lô = còn lại lúc đếm; lô phải là lô còn hàng của đúng hàng / kho
                    var open = (await lots.LotsForCountAsync(sheet.WarehouseId, count.ProductVariantId)).ToDictionary(x => x.LotId);
                    foreach (var input in count.Lots)
                    {
                        StockLotRef? lot = null;
                        if (input.StockLotId is { } lotId && !open.TryGetValue(lotId, out lot))
                            throw new BadRequestException($"Lô {lotId} không còn hàng ở kho này (chọn lại lô hoặc ghi là lô mới).");
                        line.Lots.Add(new StocktakeLotCount
                        {
                            StockLotId = input.StockLotId, ExpiresAt = lot?.ExpiresAt ?? StocktakeRules.Utc(input.ExpiresAt),
                            CountedQuantity = input.CountedQuantity, BookQuantity = lot?.Remaining ?? 0
                        });
                    }
                    counted = count.Lots.Sum(x => x.CountedQuantity);
                }
                (line.CountedQuantity, line.BookQuantity, line.CountedAt, line.CountedByUserId, line.ExpiresAt) =
                    (counted, book.GetValueOrDefault(count.ProductVariantId), now, currentUser.UserId, StocktakeRules.Utc(count.ExpiresAt));
            }
            sheet.Version++;
            await db.SaveChangesAsync(ct);
            if (transaction != null)
                await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new ConflictException("Phiếu kiểm kê vừa thay đổi (đã nộp / người khác vừa nhập), vui lòng tải lại.");
        }
        catch (DbUpdateException ex) when (transaction != null && DbConstraintErrors.IsUniqueViolation(ex))
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw await OpenElsewhereAsync(sheet.WarehouseId, newIds, ct);
        }
        catch when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw;
        }
        return await LoadDtoAsync(id, ct);
    }

    public async Task<StocktakeDto> SubmitAsync(int id, CancellationToken ct = default)
    {
        var sheet = await LoadTrackedAsync(id, ct);
        await EnsureCanCountAsync(sheet, ct);
        EnsureStatus(sheet, StocktakeStatus.Counting, "Phiếu không còn ở bước đếm.");
        var counted = sheet.Lines.Where(x => x.CountedQuantity != null).ToList();
        if (counted.Count == 0)
            throw new BadRequestException("Chưa đếm hàng nào trong phiếu.");
        var variantIds = counted.Select(x => x.ProductVariantId).ToList();
        var costs = await db.Set<VariantCost>().AsNoTracking().Where(x => variantIds.Contains(x.ProductVariantId))
            .ToDictionaryAsync(x => x.ProductVariantId, x => x.AverageCost, ct);
        foreach (var line in counted)
            line.UnitCost = costs.TryGetValue(line.ProductVariantId, out var cost) ? cost : null;
        sheet.VarianceValue = StocktakeRules.VarianceValue(counted.Select(x => (StocktakeRules.Variance(x.CountedQuantity, x.BookQuantity), x.UnitCost)));
        sheet.ApprovalThreshold = await settings.GetIntAsync(BusinessSettingKeys.InventoryStocktakeAdminApprovalAmount, ct);
        sheet.RequiresAdmin = StocktakeRules.RequiresAdmin(sheet.VarianceValue, sheet.ApprovalThreshold);
        (sheet.Status, sheet.SubmittedAt, sheet.SubmittedByUserId) = (StocktakeStatus.Submitted, Now, currentUser.UserId);
        sheet.Version++;
        outbox.Add(new StocktakeSubmitted(id));
        await SaveOrConflictAsync(ct);
        return await LoadDtoAsync(id, ct);
    }

    public async Task<StocktakeDto> ApproveAsync(int id, ApproveStocktakeDto dto, CancellationToken ct = default)
    {
        var sheet = await LoadTrackedAsync(id, ct);
        await EnsureCanReviewAsync(sheet, ct);
        EnsureStatus(sheet, StocktakeStatus.Submitted, "Phiếu không ở trạng thái chờ duyệt.");
        var overrides = (dto.SurplusExpiries ?? []).GroupBy(x => x.ProductVariantId).ToDictionary(g => g.Key, g => StocktakeRules.Utc(g.Last().ExpiresAt));
        // Dòng đã được phiếu mới hơn đếm lại (3c) không ghi sổ
        var changes = sheet.Lines.Where(x => x.SupersededByStocktakeId == null && StocktakeRules.Variance(x.CountedQuantity, x.BookQuantity) is { } v
                && (v != 0 || x.Lots.Any(l => l.CountedQuantity != l.BookQuantity)))
            .OrderBy(x => x.ProductVariantId).ToList();
        foreach (var line in changes)
            if (overrides.TryGetValue(line.ProductVariantId, out var expiresAt))
                line.ExpiresAt = expiresAt;
        // KK5: hàng theo hạn bị thừa phải có hạn trước khi ghi sổ (báo một lần mọi dòng thiếu hạn)
        // Đếm theo lô: lô mới đã có hạn, phần dư không gắn lô → lô chưa rõ hạn (cần kiểm tra lại) — chỉ dòng đếm tổng cần hạn
        var surplus = changes.Where(x => x.CountedQuantity > x.BookQuantity && x.Lots.Count == 0).ToList();
        var tracked = await lots.ExpiryTrackedAsync(surplus.Select(x => x.ProductVariantId).ToList());
        var missing = surplus.Where(x => x.ExpiresAt == null && tracked.Contains(x.ProductVariantId)).Select(x => x.ProductVariantId).ToList();
        if (missing.Count > 0)
            throw new BadRequestException($"Hàng theo hạn sử dụng bị thừa cần hạn: {string.Join(", ", await SkusAsync(missing, ct))}.");

        var ownsTransaction = db.Database.CurrentTransaction == null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            // ⚙️ Chốt trạng thái trước (Version token): hai người bấm duyệt cùng lúc → bên sau 409, sổ kho chỉ ghi một lần
            Close(sheet, StocktakeStatus.Approved, Trim(dto.Note, 500));
            await db.SaveChangesAsync(ct);
            var reason = $"Kiểm kê {StocktakeRules.Code(id)}";
            // Theo thứ tự Id (cùng thứ tự khóa dòng tồn với bán hàng); Stock có concurrency token → 409 nếu tồn vừa đổi
            foreach (var line in changes)
            {
                var delta = StocktakeRules.Variance(line.CountedQuantity, line.BookQuantity)!.Value;
                line.UnitCost = await inventory.StocktakeAdjustAsync(line.ProductVariantId, sheet.WarehouseId, delta, id, reason, line.ExpiresAt,
                    line.Lots.Count > 0 ? StocktakeRules.LotTargets(line.Lots) : null);
                line.PostedDelta = delta;
            }
            sheet.LossValue = changes.Where(x => x.PostedDelta < 0).Sum(x => -x.PostedDelta!.Value * (x.UnitCost ?? 0m));
            sheet.GainValue = changes.Where(x => x.PostedDelta > 0).Sum(x => x.PostedDelta!.Value * (x.UnitCost ?? 0m));
            outbox.Add(new StocktakeReviewed(id));
            await db.SaveChangesAsync(ct);
            if (transaction != null)
                await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new ConflictException("Phiếu hoặc tồn kho vừa thay đổi, vui lòng tải lại.");
        }
        catch when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw;
        }
        return await LoadDtoAsync(id, ct);
    }

    public async Task<StocktakeDto> RejectAsync(int id, RejectStocktakeDto dto, CancellationToken ct = default)
    {
        var note = Trim(dto.Note, 500) ?? throw new BadRequestException("Không duyệt cần ghi lý do.");
        var sheet = await LoadTrackedAsync(id, ct);
        await EnsureCanReviewAsync(sheet, ct);
        EnsureStatus(sheet, StocktakeStatus.Submitted, "Phiếu không ở trạng thái chờ duyệt.");
        Close(sheet, StocktakeStatus.Rejected, note);
        outbox.Add(new StocktakeReviewed(id));
        await SaveOrConflictAsync(ct);
        return await LoadDtoAsync(id, ct);
    }

    public async Task<StocktakeDto> CancelAsync(int id, CancellationToken ct = default)
    {
        var sheet = await LoadTrackedAsync(id, ct);
        await EnsureCanCountAsync(sheet, ct);
        EnsureStatus(sheet, StocktakeStatus.Counting, "Chỉ hủy được phiếu đang đếm (phiếu đã nộp: không duyệt).");
        sheet.Status = StocktakeStatus.Cancelled;
        foreach (var line in sheet.Lines)
            line.IsOpen = false;
        sheet.Version++;
        await SaveOrConflictAsync(ct);
        return await LoadDtoAsync(id, ct);
    }

    public async Task<List<StocktakeVarianceReportRowDto>> VarianceReportAsync(int warehouseId, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        await EnsureCanViewAsync(warehouseId, ct);
        if (from != null && to != null && from >= to)
            throw new BadRequestException("Thời gian bắt đầu phải trước thời gian kết thúc.");
        // Cộng trong bộ nhớ: SQLite (test) không SUM được decimal; số dòng theo kỳ của một kho nhỏ
        var counted = await db.Set<StocktakeLine>().AsNoTracking()
            .Join(db.Set<Stocktake>(), l => l.StocktakeId, s => s.Id, (l, s) => new { l, s })
            .Where(x => x.s.WarehouseId == warehouseId && x.s.Status == StocktakeStatus.Approved && x.l.PostedDelta != null
                        && (from == null || x.s.ReviewedAt >= from) && (to == null || x.s.ReviewedAt < to))
            .Select(x => new { x.l.ProductVariantId, Delta = x.l.PostedDelta!.Value, x.l.UnitCost }).ToListAsync(ct);
        var writtenOff = await db.Set<StockWriteOffLine>().AsNoTracking()
            .Join(db.Set<StockWriteOff>(), l => l.StockWriteOffId, s => s.Id, (l, s) => new { l, s })
            .Where(x => x.s.WarehouseId == warehouseId && (from == null || x.s.CreatedAt >= from) && (to == null || x.s.CreatedAt < to))
            .Select(x => new { x.l.ProductVariantId, x.l.Quantity, x.l.UnitCost }).ToListAsync(ct);
        var ids = counted.Select(x => x.ProductVariantId).Concat(writtenOff.Select(x => x.ProductVariantId)).Distinct().ToList();
        var names = await db.Set<ProductVariants>().AsNoTracking().Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.SKU, x.Product.ProductName }).ToDictionaryAsync(x => x.Id, ct);
        return ids.Select(id =>
        {
            var loss = counted.Where(x => x.ProductVariantId == id && x.Delta < 0).ToList();
            var gain = counted.Where(x => x.ProductVariantId == id && x.Delta > 0).ToList();
            var off = writtenOff.Where(x => x.ProductVariantId == id).ToList();
            var row = new StocktakeVarianceReportRowDto
            {
                ProductVariantId = id, Sku = names.GetValueOrDefault(id)?.SKU ?? "", ProductName = names.GetValueOrDefault(id)?.ProductName ?? "",
                LossQuantity = loss.Sum(x => -x.Delta), LossValue = loss.Sum(x => -x.Delta * (x.UnitCost ?? 0m)),
                GainQuantity = gain.Sum(x => x.Delta), GainValue = gain.Sum(x => x.Delta * (x.UnitCost ?? 0m)),
                WriteOffQuantity = off.Sum(x => x.Quantity), WriteOffValue = off.Sum(x => x.Quantity * (x.UnitCost ?? 0m))
            };
            row.NetLossValue = row.LossValue + row.WriteOffValue - row.GainValue;
            return row;
        }).OrderByDescending(x => x.NetLossValue).ThenBy(x => x.Sku).ToList();
    }

    public async Task<StocktakeShiftProductDto> SetShiftProductAsync(int productId, StocktakeShiftProductDto dto, CancellationToken ct = default)
    {
        var tracking = await db.Set<Product>().AsNoTracking().Where(x => x.Id == productId).Select(x => (ProductStockTracking?)x.StockTracking).SingleOrDefaultAsync(ct)
                       ?? throw new NotFoundException("Không tìm thấy sản phẩm.");
        if (dto.CountEveryShift && tracking != ProductStockTracking.Stocked)
            throw new BadRequestException(ProductStockTrackingRules.NoOwnStockMessage);
        var row = await db.Set<StocktakeShiftProduct>().SingleOrDefaultAsync(x => x.ProductId == productId, ct);
        if (dto.CountEveryShift && row == null)
            db.Add(new StocktakeShiftProduct { ProductId = productId, CreatedAt = Now });
        else if (!dto.CountEveryShift && row != null)
            db.Remove(row);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex)) { db.ChangeTracker.Clear(); }   // hai lần bật cùng lúc: đã đúng
        return new StocktakeShiftProductDto { ProductId = productId, CountEveryShift = dto.CountEveryShift };
    }

    public async Task<List<StocktakeShiftProductDto>> ListShiftProductsAsync(CancellationToken ct = default) =>
        await db.Set<StocktakeShiftProduct>().AsNoTracking().OrderBy(x => x.ProductId)
            .Select(x => new StocktakeShiftProductDto { ProductId = x.ProductId, CountEveryShift = true }).ToListAsync(ct);

    public async Task<StocktakeShiftStatusDto> ShiftStatusAsync(int shiftId, CancellationToken ct = default)
    {
        var shift = await shifts.ResolveAsync(shiftId, ct);
        return await ShiftStatusCoreAsync(shiftId, shift.WarehouseId, ct);
    }

    public async Task EnsureShiftCountedAsync(int shiftId, int warehouseId, CancellationToken ct = default)
    {
        var status = await ShiftStatusCoreAsync(shiftId, warehouseId, ct);
        if (!status.Required || status.Done)
            return;
        throw new ConflictException(status.StocktakeId == null || status.Status == StocktakeStatus.Counting
            ? "Cần nộp phiếu kiểm kê cuối ca (hàng \"đếm mỗi ca\") trước khi đóng ca."
            : $"Phiếu kiểm kê cuối ca chưa đếm: {string.Join(", ", status.MissingSkus)}.");
    }

    // Bắt buộc = công tắc bật + kho có hàng "đếm mỗi ca"; xong = phiếu cuối ca mới nhất (bỏ phiếu hủy / không duyệt) đã nộp hoặc đã duyệt
    // và đã đếm đủ danh sách hiện tại
    private async Task<StocktakeShiftStatusDto> ShiftStatusCoreAsync(int shiftId, int warehouseId, CancellationToken ct)
    {
        var result = new StocktakeShiftStatusDto { ShiftId = shiftId };
        if (await settings.GetIntAsync(BusinessSettingKeys.FoodShiftStocktakeRequired, ct) != 1)
            return result;
        var list = await ShiftVariants(warehouseId).ToListAsync(ct);
        if (list.Count == 0)
            return result;
        result.Required = true;
        var sheet = await db.Set<Stocktake>().AsNoTracking()
            .Where(x => x.ShiftId == shiftId && x.WarehouseId == warehouseId && x.Status != StocktakeStatus.Cancelled && x.Status != StocktakeStatus.Rejected)
            .OrderByDescending(x => x.Id).Select(x => new { x.Id, x.Status }).FirstOrDefaultAsync(ct);
        var counted = sheet == null ? [] : await db.Set<StocktakeLine>().AsNoTracking()
            .Where(x => x.StocktakeId == sheet.Id && x.CountedQuantity != null).Select(x => x.ProductVariantId).ToListAsync(ct);
        result.MissingSkus = await SkusAsync(list.Except(counted).ToList(), ct);
        (result.StocktakeId, result.Status) = (sheet?.Id, sheet?.Status);
        result.Done = sheet is { Status: StocktakeStatus.Submitted or StocktakeStatus.Approved } && result.MissingSkus.Count == 0;
        return result;
    }

    // Hàng "đếm mỗi ca" có dòng tồn ở kho này (cửa hàng không bán thì không bắt đếm)
    private IQueryable<int> ShiftVariants(int warehouseId)
    {
        var flagged = db.Set<StocktakeShiftProduct>().Select(x => x.ProductId);
        var inWarehouse = db.Stocks.Where(s => s.WarehouseID == warehouseId).Select(s => s.ProductVariantID);
        return db.Set<ProductVariants>().Where(x => flagged.Contains(x.ProductID) && x.Product.StockTracking == ProductStockTracking.Stocked
                                                    && inWarehouse.Contains(x.Id)).OrderBy(x => x.Id).Select(x => x.Id);
    }

    // ---------- helpers ----------

    // 3c: hàng đang ở phiếu khác của kho — phiếu đang đếm → 409; phiếu đã nộp chờ duyệt → phiếu mới thay các dòng đó
    // (dòng cũ đóng, không ghi sổ khi duyệt phiếu cũ: tránh ghi chênh lệch hai lần). ⚙️ Version phiếu cũ tăng → duyệt phiếu cũ đồng thời: 409.
    private async Task<List<StocktakeLine>> TakeOverAsync(int warehouseId, IReadOnlyCollection<int> variantIds, int? exceptId, CancellationToken ct)
    {
        var except = exceptId ?? 0;
        var busy = await db.Set<StocktakeLine>()
            .Where(x => x.WarehouseId == warehouseId && x.IsOpen && variantIds.Contains(x.ProductVariantId) && x.StocktakeId != except).ToListAsync(ct);
        if (busy.Count == 0)
            return busy;
        var ownerIds = busy.Select(x => x.StocktakeId).Distinct().ToList();
        var owners = await db.Set<Stocktake>().Where(x => ownerIds.Contains(x.Id)).ToListAsync(ct);
        var counting = owners.Where(x => x.Status != StocktakeStatus.Submitted).Select(x => x.Id).ToHashSet();
        if (counting.Count > 0)
            throw await OpenElsewhereAsync(warehouseId, busy.Where(x => counting.Contains(x.StocktakeId)).Select(x => x.ProductVariantId).ToList(), ct);
        foreach (var line in busy)
            line.IsOpen = false;
        foreach (var owner in owners)
            owner.Version++;
        return busy;
    }

    // Đếm / nộp / hủy: Admin, người thao tác kho; phiếu cuối ca: thêm người bán được ở cửa hàng của ca khi ca còn mở
    private async Task EnsureCanCountAsync(Stocktake sheet, CancellationToken ct)
    {
        if (IsAdmin || await operators.CanOperateAsync(sheet.WarehouseId, ct))
            return;
        if (sheet.ShiftId is not { } shiftId)
            throw new ForbiddenException("Bạn không phụ trách kho này.");
        if (!(await shifts.ResolveAsync(shiftId, ct)).IsOpen)
            throw new ConflictException("Ca đã đóng: chỉ quản lý kho / cửa hàng sửa phiếu này.");
    }

    private void Close(Stocktake sheet, StocktakeStatus status, string? note)
    {
        (sheet.Status, sheet.ReviewedAt, sheet.ReviewedByUserId, sheet.ReviewNote) = (status, Now, currentUser.UserId, note);
        foreach (var line in sheet.Lines)
            line.IsOpen = false;
        sheet.Version++;
    }

    private async Task SaveOrConflictAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConflictException("Phiếu kiểm kê vừa thay đổi, vui lòng tải lại."); }
    }

    private static void EnsureStatus(Stocktake sheet, StocktakeStatus expected, string message)
    {
        if (sheet.Status != expected)
            throw new ConflictException(message);
    }

    private async Task<List<int>> SelectVariantsAsync(CreateStocktakeDto dto, CancellationToken ct)
    {
        var modes = (dto.ProductVariantIds is { Count: > 0 } ? 1 : 0) + (dto.CategoryId != null ? 1 : 0) + (dto.AllStocked ? 1 : 0) + (dto.ShiftList ? 1 : 0);
        if (modes != 1)
            throw new BadRequestException("Chọn đúng một cách lấy hàng: danh sách hàng, một nhóm, mọi hàng đang có tồn, hoặc hàng \"đếm mỗi ca\".");
        if (dto.ShiftList)
            return await ShiftVariants(dto.WarehouseId).Take(StocktakeRules.MaxLines + 1).ToListAsync(ct);
        if (dto.ProductVariantIds is { Count: > 0 } list)
        {
            var distinct = list.Distinct().ToList();
            var stocked = await StockedVariants(distinct).ToListAsync(ct);
            return stocked.Count == distinct.Count ? stocked.Order().ToList()
                : throw new BadRequestException("Có hàng không tồn tại hoặc không có tồn riêng (món làm khi gọi / không theo dõi tồn).");
        }
        var inWarehouse = db.Stocks.Where(s => s.WarehouseID == dto.WarehouseId).Select(s => s.ProductVariantID);
        var query = db.Set<ProductVariants>().Where(x => x.Product.StockTracking == ProductStockTracking.Stocked);
        // Nhóm: mọi hàng có tồn riêng của nhóm (kể cả chưa có dòng tồn ở kho — đếm thấy thì thành thừa); tất cả: hàng đang có dòng tồn ở kho
        query = dto.CategoryId is { } categoryId ? query.Where(x => x.Product.CategoryID == categoryId) : query.Where(x => inWarehouse.Contains(x.Id));
        return await query.OrderBy(x => x.Id).Select(x => x.Id).Take(StocktakeRules.MaxLines + 1).ToListAsync(ct);
    }

    private IQueryable<int> StockedVariants(List<int> ids) =>
        db.Set<ProductVariants>().Where(x => ids.Contains(x.Id) && x.Product.StockTracking == ProductStockTracking.Stocked).Select(x => x.Id);

    private async Task<ConflictException> OpenElsewhereAsync(int warehouseId, List<int> variantIds, CancellationToken ct)
    {
        var busy = await db.Set<StocktakeLine>().AsNoTracking().Where(x => x.WarehouseId == warehouseId && x.IsOpen && variantIds.Contains(x.ProductVariantId))
            .Select(x => new { x.ProductVariantId, x.StocktakeId }).ToListAsync(ct);
        var skus = await SkusAsync(busy.Select(x => x.ProductVariantId).ToList(), ct);
        return new ConflictException(busy.Count == 0 ? "Phiếu kiểm kê vừa thay đổi, vui lòng thử lại."
            : $"Hàng đang nằm trong phiếu kiểm kê khác chưa xong ({string.Join(", ", busy.Select(x => StocktakeRules.Code(x.StocktakeId)).Distinct())}): {string.Join(", ", skus)}.");
    }

    private async Task<List<string>> SkusAsync(List<int> variantIds, CancellationToken ct) =>
        await db.Set<ProductVariants>().AsNoTracking().Where(x => variantIds.Contains(x.Id)).OrderBy(x => x.Id).Select(x => x.SKU).ToListAsync(ct);

    private async Task<Stocktake> LoadTrackedAsync(int id, CancellationToken ct) =>
        await db.Set<Stocktake>().Include(x => x.Lines).ThenInclude(x => x.Lots).SingleOrDefaultAsync(x => x.Id == id, ct)
        ?? throw new NotFoundException("Không tìm thấy phiếu kiểm kê.");

    private Task<int?> FindIdAsync(int warehouseId, string key, CancellationToken ct) =>
        db.Set<Stocktake>().AsNoTracking().Where(x => x.WarehouseId == warehouseId && x.IdempotencyKey == key).Select(x => (int?)x.Id).SingleOrDefaultAsync(ct);

    private async Task EnsureCanOperateAsync(int warehouseId, CancellationToken ct)
    {
        if (!IsAdmin)
            await operators.EnsureCanOperateAsync(warehouseId, ct);
    }

    // Xem phiếu / báo cáo: người thao tác kho hoặc người được xem kho (Admin mọi kho)
    private async Task EnsureCanViewAsync(int warehouseId, CancellationToken ct)
    {
        if (!IsAdmin && !await operators.CanOperateAsync(warehouseId, ct) && !await warehouses.CanAsync(warehouseId, WarehouseAccess.View, ct))
            throw new ForbiddenException("Không có quyền xem kho này.");
    }

    // KK4: chênh lệch vượt ngưỡng (snapshot lúc nộp) → chỉ Admin; còn lại người thao tác kho
    private async Task EnsureCanReviewAsync(Stocktake sheet, CancellationToken ct)
    {
        if (IsAdmin)
            return;
        if (sheet.RequiresAdmin)
            throw new ForbiddenException($"Chênh lệch kiểm kê vượt {sheet.ApprovalThreshold:N0}: cần Admin duyệt.");
        await operators.EnsureCanOperateAsync(sheet.WarehouseId, ct);
    }

    private static string? Trim(string? value, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
            return null;
        return text.Length <= max ? text : throw new BadRequestException($"Ghi chú tối đa {max} ký tự.");
    }

    // Một chỗ map phiếu → DTO (đếm mù: phiếu đang đếm không lộ sổ / chênh lệch)
    private async Task<StocktakeDto> LoadDtoAsync(int id, CancellationToken ct)
    {
        var sheet = await db.Set<Stocktake>().AsNoTracking().Include(x => x.Lines).ThenInclude(x => x.Lots).SingleAsync(x => x.Id == id, ct);
        var variantIds = sheet.Lines.Select(x => x.ProductVariantId).ToList();
        var names = await db.Set<ProductVariants>().AsNoTracking().Where(x => variantIds.Contains(x.Id))
            .Select(x => new { x.Id, x.SKU, x.Product.ProductName }).ToDictionaryAsync(x => x.Id, ct);
        var tracked = await lots.ExpiryTrackedAsync(variantIds);
        var blind = sheet.Status == StocktakeStatus.Counting;
        // Đang đếm: lô để chọn cho hàng theo lô (chỉ hạn)
        var countable = new Dictionary<int, IReadOnlyList<StockLotRef>>();
        if (blind)
            foreach (var variantId in variantIds.Where(tracked.Contains))
                countable[variantId] = await lots.LotsForCountAsync(sheet.WarehouseId, variantId);
        var dto = ToDto(sheet, sheet.Lines.Count, sheet.Lines.Count(x => x.CountedQuantity != null));
        dto.Lines = sheet.Lines.OrderBy(x => x.ProductVariantId).Select(x =>
        {
            var variance = blind ? null : StocktakeRules.Variance(x.CountedQuantity, x.BookQuantity);
            return new StocktakeLineDto
            {
                ProductVariantId = x.ProductVariantId, Sku = names.GetValueOrDefault(x.ProductVariantId)?.SKU ?? "",
                ProductName = names.GetValueOrDefault(x.ProductVariantId)?.ProductName ?? "", TracksExpiry = tracked.Contains(x.ProductVariantId),
                CountedQuantity = x.CountedQuantity, CountedAt = x.CountedAt, ExpiresAt = x.ExpiresAt,
                BookQuantity = blind ? null : x.BookQuantity, Variance = variance, UnitCost = blind ? null : x.UnitCost,
                VarianceValue = variance is { } v ? v * (x.UnitCost ?? 0m) : null, PostedDelta = x.PostedDelta,
                SupersededByStocktakeId = x.SupersededByStocktakeId,
                Lots = x.Lots.OrderBy(l => l.ExpiresAt == null).ThenBy(l => l.ExpiresAt).ThenBy(l => l.Id).Select(l => new StocktakeLotCountDto
                {
                    StockLotId = l.StockLotId, ExpiresAt = l.ExpiresAt, CountedQuantity = l.CountedQuantity,
                    BookQuantity = blind ? null : l.BookQuantity, Variance = blind ? null : l.CountedQuantity - l.BookQuantity
                }).ToList(),
                CountableLots = countable.GetValueOrDefault(x.ProductVariantId)?.Select(l => new StocktakeCountableLotDto { StockLotId = l.LotId, ExpiresAt = l.ExpiresAt }).ToList() ?? []
            };
        }).ToList();
        return dto;
    }

    private static StocktakeDto ToDto(Stocktake x, int total, int counted) => new()
    {
        StocktakeId = x.Id, Code = StocktakeRules.Code(x.Id), WarehouseId = x.WarehouseId, Status = x.Status, ShiftId = x.ShiftId, Note = x.Note,
        CreatedByUserId = x.CreatedByUserId, CreatedAt = x.CreatedAt, SubmittedByUserId = x.SubmittedByUserId, SubmittedAt = x.SubmittedAt,
        VarianceValue = x.Status == StocktakeStatus.Counting ? null : x.VarianceValue,
        ApprovalThreshold = x.Status == StocktakeStatus.Counting ? null : x.ApprovalThreshold, RequiresAdmin = x.RequiresAdmin,
        ReviewedByUserId = x.ReviewedByUserId, ReviewedAt = x.ReviewedAt, ReviewNote = x.ReviewNote, LossValue = x.LossValue, GainValue = x.GainValue,
        TotalLines = total, CountedLines = counted
    };
}

[ApiController]
[Authorize]
public class StocktakesController(IStocktakeService service) : ControllerBase
{
    [HttpPost("api/inventory/stocktakes")]
    [ProducesResponseType<StocktakeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(CreateStocktakeDto dto, CancellationToken ct) => Ok(await service.CreateAsync(dto, ct));

    [HttpGet("api/inventory/stocktakes")]
    [ProducesResponseType<List<StocktakeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] int warehouseId, [FromQuery] StocktakeStatus? status, CancellationToken ct) =>
        Ok(await service.ListAsync(warehouseId, status, ct));

    // KK6: hao hụt kiểm kê + hủy hàng theo kỳ của một kho
    [HttpGet("api/inventory/stocktakes/variance-report")]
    [ProducesResponseType<List<StocktakeVarianceReportRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> VarianceReport([FromQuery] int warehouseId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct) =>
        Ok(await service.VarianceReportAsync(warehouseId, from, to, ct));

    // 3c: hàng "đếm mỗi ca" (Admin bật / tắt theo sản phẩm)
    [HttpGet("api/inventory/stocktakes/shift-products")]
    [ProducesResponseType<List<StocktakeShiftProductDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ShiftProducts(CancellationToken ct) => Ok(await service.ListShiftProductsAsync(ct));

    [Authorize(Roles = "Admin")]
    [HttpPut("api/inventory/stocktakes/shift-products/{productId:int}")]
    [ProducesResponseType<StocktakeShiftProductDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetShiftProduct(int productId, StocktakeShiftProductDto dto, CancellationToken ct) =>
        Ok(await service.SetShiftProductAsync(productId, dto, ct));

    // 3c: ca này có phải nộp phiếu cuối ca không / đã đủ chưa (màn hình đóng ca)
    [HttpGet("api/inventory/stocktakes/shift-status/{shiftId:int}")]
    [ProducesResponseType<StocktakeShiftStatusDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ShiftStatus(int shiftId, CancellationToken ct) => Ok(await service.ShiftStatusAsync(shiftId, ct));

    [HttpGet("api/inventory/stocktakes/{id:int}")]
    [ProducesResponseType<StocktakeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await service.GetAsync(id, ct));

    [HttpPut("api/inventory/stocktakes/{id:int}/counts")]
    [ProducesResponseType<StocktakeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RecordCounts(int id, RecordStocktakeCountsDto dto, CancellationToken ct) => Ok(await service.RecordCountsAsync(id, dto, ct));

    [HttpPost("api/inventory/stocktakes/{id:int}/submit")]
    [ProducesResponseType<StocktakeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Submit(int id, CancellationToken ct) => Ok(await service.SubmitAsync(id, ct));

    [HttpPost("api/inventory/stocktakes/{id:int}/approve")]
    [ProducesResponseType<StocktakeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Approve(int id, ApproveStocktakeDto dto, CancellationToken ct) => Ok(await service.ApproveAsync(id, dto, ct));

    [HttpPost("api/inventory/stocktakes/{id:int}/reject")]
    [ProducesResponseType<StocktakeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reject(int id, RejectStocktakeDto dto, CancellationToken ct) => Ok(await service.RejectAsync(id, dto, ct));

    [HttpPost("api/inventory/stocktakes/{id:int}/cancel")]
    [ProducesResponseType<StocktakeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct) => Ok(await service.CancelAsync(id, ct));
}

// Nộp phiếu → người duyệt (vượt ngưỡng: Admin; còn lại: người thao tác kho trừ người nộp); quyết định → người lập + người nộp
public sealed class StocktakeNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients, IStockOperators operators, StoreDbContext db)
    : IDomainEventHandler<StocktakeSubmitted>, IDomainEventHandler<StocktakeReviewed>
{
    private const string Rule = nameof(StocktakeNotificationRule);

    public async Task HandleAsync(StocktakeSubmitted e, CancellationToken cancellationToken)
    {
        var sheet = await LoadAsync(e.StocktakeId, cancellationToken);
        if (sheet == null || sheet.Status != StocktakeStatus.Submitted)
            return;
        var users = sheet.RequiresAdmin
            ? await recipients.AdminsAsync(cancellationToken)
            : (await operators.UserIdsAsync([sheet.WarehouseId], cancellationToken)).Where(x => x != sheet.SubmittedByUserId).ToList();
        if (users.Count == 0)
            return;
        var code = StocktakeRules.Code(sheet.Id);
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "reviewers"), NotificationTypes.StocktakeReviewPending, $"Phiếu kiểm kê {code} cần duyệt",
            $"{sheet.Warehouse}: phiếu {code} đã nộp, chênh lệch {sheet.VarianceValue:N0}" + (sheet.RequiresAdmin ? $" (vượt {sheet.ApprovalThreshold:N0}, cần Admin)." : "."),
            users, Data(sheet.Id)), cancellationToken);
    }

    public async Task HandleAsync(StocktakeReviewed e, CancellationToken cancellationToken)
    {
        var sheet = await LoadAsync(e.StocktakeId, cancellationToken);
        if (sheet == null || sheet.Status is not (StocktakeStatus.Approved or StocktakeStatus.Rejected))
            return;
        var users = new[] { sheet.CreatedByUserId, sheet.SubmittedByUserId ?? sheet.CreatedByUserId }.Distinct()
            .Where(x => x != sheet.ReviewedByUserId).ToList();
        if (users.Count == 0)
            return;
        var code = StocktakeRules.Code(sheet.Id);
        var (title, body) = sheet.Status == StocktakeStatus.Approved
            ? ($"Phiếu kiểm kê {code} đã duyệt", $"Đã ghi sổ: hao hụt {sheet.LossValue:N0}, thừa {sheet.GainValue:N0}.")
            : ($"Phiếu kiểm kê {code} không được duyệt", $"Lý do: {sheet.ReviewNote}. Đếm lại bằng phiếu mới.");
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "counters"), NotificationTypes.StocktakeReviewed, title, body, users, Data(sheet.Id)), cancellationToken);
    }

    private sealed record SheetInfo(int Id, int WarehouseId, string Warehouse, StocktakeStatus Status, bool RequiresAdmin, decimal VarianceValue,
        decimal ApprovalThreshold, decimal LossValue, decimal GainValue, string? ReviewNote, int CreatedByUserId, int? SubmittedByUserId, int? ReviewedByUserId);

    private Task<SheetInfo?> LoadAsync(int id, CancellationToken ct) =>
        (from x in db.Set<Stocktake>().AsNoTracking()
         join w in db.Set<Warehouse>() on x.WarehouseId equals w.Id
         where x.Id == id
         select new SheetInfo(x.Id, x.WarehouseId, w.WarehouseName, x.Status, x.RequiresAdmin, x.VarianceValue, x.ApprovalThreshold, x.LossValue, x.GainValue,
             x.ReviewNote, x.CreatedByUserId, x.SubmittedByUserId, x.ReviewedByUserId))
        .SingleOrDefaultAsync(ct);

    private static object Data(int id) => new { entityType = "stocktake", entityId = id, link = $"/inventory/stocktakes/{id}" };
}
