using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// Bản thật của IStockLotLedger (module StockLots). Chạy trong transaction / unit of work của lõi kho; không SaveChanges.
// ⚙️ Đồng thời: lõi đã đổi Stock (concurrency token) trong cùng lần lưu → hai lần xuất cùng (kho, variant) song song: bên sau 409, lô không lệch.
public sealed class StockLotLedger(StoreDbContext db, IBusinessSettingsService settings, TimeProvider time) : IStockLotLedger
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task ApplyAsync(Stock stock, InventoryTransaction entry, int signedQuantity, StockLotHint hint)
    {
        var targeted = hint.Targets is { Count: > 0 };
        if ((signedQuantity == 0 && !targeted) || await ConfigAsync(stock.ProductVariantID) is not { } config)
            return;
        var lots = await OpenLotsAsync(stock);
        Heal(stock, lots, stock.OnHand - signedQuantity, entry);
        if (targeted)
        {
            signedQuantity = await ApplyTargetsAsync(stock, lots, entry, signedQuantity, hint.Targets!);
            if (signedQuantity == 0)
                return;
            if (signedQuantity < 0)
            {
                IssueResidual(stock, lots, entry, -signedQuantity, hint.Targets!);
                return;
            }
            Add(stock, entry, signedQuantity, hint.ExpiresAt);   // phần dư (lô vừa bị xuất bớt sau lúc đếm…) → lô chưa rõ hạn
            return;
        }
        if (signedQuantity > 0)
            await ReceiveAsync(stock, entry, signedQuantity, hint, config.ShelfLifeMinutes);
        else
            Issue(stock, lots, entry, -signedQuantity, hint.ExpiredFirst);
    }

    public async Task EnsureReservableAsync(Stock stock, int quantity)
    {
        if (await ConfigAsync(stock.ProductVariantID) is null)
            return;
        var lots = await OpenLotsAsync(stock);
        var gap = Math.Max(0, stock.OnHand - lots.Sum(x => x.Remaining));   // phần chưa vào lô = chưa rõ hạn (dùng được)
        var usable = StockLotRules.Usable(lots, Now) + gap;
        if (usable - stock.ReservedQuantity < quantity)
        {
            var sku = await db.Set<ProductVariants>().Where(x => x.Id == stock.ProductVariantID).Select(x => x.SKU).SingleAsync();
            throw new ConflictException($"{sku}: {StockLotRules.ExpiredOnlyMessage}");
        }
    }

    public async Task<IReadOnlySet<int>> ExpiryTrackedAsync(IReadOnlyCollection<int> productVariantIds)
    {
        if (productVariantIds.Count == 0 || await settings.GetIntAsync(BusinessSettingKeys.InventoryLotTrackingEnabled) != 1)
            return new HashSet<int>();
        var tracked = db.Set<StockLotProduct>().Where(x => x.TracksExpiry).Select(x => x.ProductId);
        return (await db.Set<ProductVariants>().Where(x => productVariantIds.Contains(x.Id) && tracked.Contains(x.ProductID))
            .Select(x => x.Id).ToListAsync()).ToHashSet();
    }

    public async Task<IReadOnlyList<StockLotRef>> LotsForCountAsync(int warehouseId, int productVariantId)
    {
        if ((await ExpiryTrackedAsync([productVariantId])).Count == 0)
            return [];
        return await db.Set<StockLot>().AsNoTracking()
            .Where(x => x.WarehouseId == warehouseId && x.ProductVariantId == productVariantId && x.Remaining > 0)
            .OrderBy(x => x.ExpiresAt == null).ThenBy(x => x.ExpiresAt).ThenBy(x => x.Id)
            .Select(x => new StockLotRef(x.Id, x.ExpiresAt, x.Remaining)).ToListAsync();
    }

    // 3b-2: từng lô đếm được — lệch + → cộng đúng lô (lô mới tìm thấy → lô mới theo hạn), − → bớt đúng lô (lô đã vơi hơn lúc đếm → chỉ bớt
    // phần còn). Trả phần chênh lệch chưa ghi (hàng "chưa rõ hạn" lúc đếm, phần không bớt được)
    private async Task<int> ApplyTargetsAsync(Stock stock, List<StockLot> lots, InventoryTransaction entry, int signedQuantity, IReadOnlyList<StockLotTarget> targets)
    {
        foreach (var target in targets.Where(x => x.Delta != 0))
        {
            if (target.StockLotId is not { } lotId)
            {
                if (target.Delta < 0)
                    continue;
                Add(stock, entry, target.Delta, target.ExpiresAt ?? throw new BadRequestException("Lô mới tìm thấy khi kiểm kê cần hạn sử dụng."));
                signedQuantity -= target.Delta;
                continue;
            }
            var lot = lots.FirstOrDefault(x => x.Id == lotId) ?? await db.Set<StockLot>()
                .SingleOrDefaultAsync(x => x.Id == lotId && x.WarehouseId == stock.WarehouseID && x.ProductVariantId == stock.ProductVariantID);
            if (lot == null)
                continue;
            if (!lots.Contains(lot))
                lots.Add(lot);
            var change = target.Delta > 0 ? target.Delta : -Math.Min(-target.Delta, lot.Remaining);
            if (change == 0)
                continue;
            lot.Remaining += change;
            Move(lot, entry, change);
            signedQuantity -= change;
        }
        return signedQuantity;
    }

    // Phần thiếu còn lại sau khi ghi theo lô: trước hết là lô chưa rõ hạn KHÔNG được đếm (hàng chưa xếp lô lúc đếm), rồi hết hạn trước
    private void IssueResidual(Stock stock, List<StockLot> lots, InventoryTransaction entry, int quantity, IReadOnlyList<StockLotTarget> targets)
    {
        var counted = targets.Where(x => x.StockLotId != null).Select(x => x.StockLotId!.Value).ToHashSet();
        var unknown = lots.Where(x => x.ExpiresAt == null && x.Remaining > 0 && !counted.Contains(x.Id)).OrderBy(x => x.Id).ToList();
        foreach (var lot in unknown)
        {
            if (quantity == 0)
                return;
            var take = Math.Min(quantity, lot.Remaining);
            lot.Remaining -= take;
            Move(lot, entry, -take);
            quantity -= take;
        }
        if (quantity > 0)
            Issue(stock, lots, entry, quantity, expiredFirst: true);
    }

    public async Task<IReadOnlyDictionary<int, int>> ExpiredQuantitiesAsync(int warehouseId, IReadOnlyCollection<int> productVariantIds)
    {
        var tracked = (await ExpiryTrackedAsync(productVariantIds)).ToList();
        if (tracked.Count == 0)
            return new Dictionary<int, int>();
        var now = Now;
        return (await db.Set<StockLot>().AsNoTracking()
                .Where(x => x.WarehouseId == warehouseId && tracked.Contains(x.ProductVariantId) && x.Remaining > 0 && x.ExpiresAt != null && x.ExpiresAt <= now)
                .Select(x => new { x.ProductVariantId, x.Remaining }).ToListAsync())
            .GroupBy(x => x.ProductVariantId).ToDictionary(g => g.Key, g => g.Sum(x => x.Remaining));
    }

    // null = không theo lô (shop tắt, hoặc sản phẩm không theo hạn)
    private async Task<StockLotProduct?> ConfigAsync(int variantId)
    {
        if (await settings.GetIntAsync(BusinessSettingKeys.InventoryLotTrackingEnabled) != 1)
            return null;
        var productId = await db.Set<ProductVariants>().Where(x => x.Id == variantId).Select(x => x.ProductID).SingleAsync();
        return await db.Set<StockLotProduct>().AsNoTracking().SingleOrDefaultAsync(x => x.ProductId == productId && x.TracksExpiry);
    }

    private Task<List<StockLot>> OpenLotsAsync(Stock stock) =>
        db.Set<StockLot>().Where(x => x.WarehouseId == stock.WarehouseID && x.ProductVariantId == stock.ProductVariantID && x.Remaining > 0).ToListAsync();

    // Tự cân bằng: tồn trước lần này lớn hơn tổng lô → lô "chưa rõ hạn" cho phần thiếu; nhỏ hơn (lệch do sửa tay) → bớt lô (hết hạn trước)
    private void Heal(Stock stock, List<StockLot> lots, int before, InventoryTransaction entry)
    {
        var gap = before - lots.Sum(x => x.Remaining);
        if (gap > 0)
            lots.Add(NewLot(stock, null, gap, null, null));
        else if (gap < 0 && StockLotRules.Allocate(StockLotRules.PickOrder(lots, Now, expiredFirst: true), -gap) is { } trims)
            foreach (var (lot, take) in trims)
                lot.Remaining -= take;
    }

    private async Task ReceiveAsync(Stock stock, InventoryTransaction entry, int quantity, StockLotHint hint, int? shelfLifeMinutes)
    {
        switch (entry.Type)
        {
            case InventoryTransactionType.Return when entry.OrderID is { } orderId:
                quantity = await ReturnToLotsAsync(stock, entry, quantity, orderId);
                break;
            case InventoryTransactionType.TransferIn when entry.StockTransferId is { } transferId:
                quantity = await ReceiveTransferAsync(stock, entry, quantity, transferId);
                break;
            case InventoryTransactionType.ConvertIn when entry.StockConversionId is { } conversionId:
                Add(stock, entry, quantity, await ConversionExpiryAsync(conversionId));
                return;
            case InventoryTransactionType.ProductionIn:
                Add(stock, entry, quantity, shelfLifeMinutes is { } minutes ? Now.AddMinutes(minutes) : hint.ExpiresAt);
                return;
            case InventoryTransactionType.Received:
                // LT2: sản phẩm theo hạn phải có hạn khi nhập
                if (hint.ExpiresAt == null)
                    throw new BadRequestException("Sản phẩm theo hạn sử dụng: nhập hạn sử dụng (ExpiresAt) cho lô hàng.");
                Add(stock, entry, quantity, StockLotRules.Expired(hint.ExpiresAt, Now)
                    ? throw new BadRequestException("Hạn sử dụng đã qua: không nhập hàng hết hạn.") : hint.ExpiresAt);
                return;
            case InventoryTransactionType.StocktakeIn:
                // KK5: kiểm kê thừa phải có hạn; hàng tìm thấy đã hết hạn vẫn ghi (thành lô hết hạn, chỉ hủy được)
                Add(stock, entry, quantity, hint.ExpiresAt ?? throw new BadRequestException("Sản phẩm theo hạn sử dụng: kiểm kê thừa cần hạn sử dụng."));
                return;
        }
        if (quantity > 0)
            Add(stock, entry, quantity, hint.ExpiresAt);
    }

    private async Task<DateTime?> ConversionExpiryAsync(int conversionId)
    {
        // ConvertOut và ConvertIn lưu cùng lần: SQL chưa thấy movement vừa xuất, cần đọc cả phần Added trong unit of work.
        var pending = db.ChangeTracker.Entries<StockLotMovement>().Where(x => x.State == EntityState.Added)
            .Select(x => x.Entity).Where(x => x.Quantity < 0 && x.InventoryTransaction is { Type: InventoryTransactionType.ConvertOut } entry
                && entry.StockConversionId == conversionId).Select(x => x.StockLot.ExpiresAt).ToList();
        pending.Add(await db.Set<StockLotMovement>().Where(m => m.Quantity < 0 && m.InventoryTransaction!.StockConversionId == conversionId
            && m.InventoryTransaction.Type == InventoryTransactionType.ConvertOut).MinAsync(m => m.StockLot.ExpiresAt));
        return pending.Min();
    }

    // LT8: về đúng các lô đã xuất cho đơn (trừ phần đã trả trước đó); còn lại → lô chưa rõ hạn. Trả → số còn chưa xếp lô
    private async Task<int> ReturnToLotsAsync(Stock stock, InventoryTransaction entry, int quantity, int orderId)
    {
        var touched = await db.Set<StockLotMovement>()
            .Where(m => m.StockLot.WarehouseId == stock.WarehouseID && m.StockLot.ProductVariantId == stock.ProductVariantID
                && m.InventoryTransaction!.OrderID == orderId
                && (m.InventoryTransaction.Type == InventoryTransactionType.Sale || m.InventoryTransaction.Type == InventoryTransactionType.Return))
            .GroupBy(m => m.StockLotId).Select(g => new { LotId = g.Key, Net = -g.Sum(m => m.Quantity) }).Where(x => x.Net > 0).ToListAsync();
        foreach (var source in touched.OrderByDescending(x => x.LotId))
        {
            if (quantity == 0) break;
            var back = Math.Min(source.Net, quantity);
            var lot = await db.Set<StockLot>().SingleAsync(x => x.Id == source.LotId);
            lot.Remaining += back;
            Move(lot, entry, back);
            quantity -= back;
        }
        return quantity;
    }

    // Lô ở kho đến = hạn của các lô đã xuất ở kho đi cho phiếu này (trừ phần đã nhận ở lần nhận trước); còn lại → chưa rõ hạn
    private async Task<int> ReceiveTransferAsync(Stock stock, InventoryTransaction entry, int quantity, int transferId)
    {
        var shipped = await db.Set<StockLotMovement>()
            .Where(m => m.Quantity < 0 && m.InventoryTransaction!.StockTransferId == transferId && m.InventoryTransaction.Type == InventoryTransactionType.TransferOut
                && m.StockLot.ProductVariantId == stock.ProductVariantID)
            .GroupBy(m => new { m.StockLotId, m.StockLot.ExpiresAt }).Select(g => new { g.Key.StockLotId, g.Key.ExpiresAt, Qty = -g.Sum(m => m.Quantity) })
            .ToListAsync();
        var sourceIds = shipped.Select(x => x.StockLotId).ToList();
        var received = await db.Set<StockLot>().Where(x => x.SourceLotId != null && sourceIds.Contains(x.SourceLotId.Value)
                && x.SourceType == InventoryTransactionType.TransferIn && x.WarehouseId == stock.WarehouseID)
            .GroupBy(x => x.SourceLotId!.Value).Select(g => new { Id = g.Key, Qty = g.Sum(x => x.Quantity) }).ToDictionaryAsync(x => x.Id, x => x.Qty);
        foreach (var source in shipped.OrderBy(x => x.ExpiresAt == null).ThenBy(x => x.ExpiresAt))
        {
            if (quantity == 0) break;
            var take = Math.Min(quantity, source.Qty - received.GetValueOrDefault(source.StockLotId));
            if (take <= 0) continue;
            Add(stock, entry, take, source.ExpiresAt, source.StockLotId);
            quantity -= take;
        }
        return quantity;
    }

    private void Issue(Stock stock, List<StockLot> lots, InventoryTransaction entry, int quantity, bool expiredFirst)
    {
        var picks = StockLotRules.Allocate(StockLotRules.PickOrder(lots, Now, expiredFirst), quantity)
            ?? throw new ConflictException($"Sản phẩm {stock.ProductVariantID}: {StockLotRules.ExpiredOnlyMessage}");
        foreach (var (lot, take) in picks)
        {
            lot.Remaining -= take;
            Move(lot, entry, -take);
        }
    }

    private void Add(Stock stock, InventoryTransaction entry, int quantity, DateTime? expiresAt, int? sourceLotId = null)
    {
        var lot = NewLot(stock, expiresAt, quantity, entry.Type, sourceLotId);
        Move(lot, entry, quantity);
    }

    private StockLot NewLot(Stock stock, DateTime? expiresAt, int quantity, InventoryTransactionType? type, int? sourceLotId)
    {
        var lot = new StockLot
        {
            WarehouseId = stock.WarehouseID, ProductVariantId = stock.ProductVariantID, ExpiresAt = expiresAt, ReceivedAt = Now,
            Quantity = quantity, Remaining = quantity, SourceType = type, SourceLotId = sourceLotId
        };
        db.Add(lot);
        return lot;
    }

    private void Move(StockLot lot, InventoryTransaction entry, int quantity) =>
        db.Add(new StockLotMovement { StockLot = lot, InventoryTransaction = entry, Quantity = quantity, CreatedAt = Now });
}

public interface IStockLotService
{
    Task<StockLotProductDto> SetProductAsync(int productId, StockLotProductDto dto, CancellationToken ct = default);
    Task<List<StockLotDto>> ListAsync(int warehouseId, int? productVariantId, int? expiringWithinDays, CancellationToken ct = default);
}

public sealed class StockLotService(StoreDbContext db, IWarehouseScope warehouses, IStockOperators operators, TimeProvider time) : IStockLotService
{
    public async Task<StockLotProductDto> SetProductAsync(int productId, StockLotProductDto dto, CancellationToken ct = default)
    {
        if (!await db.Set<Product>().AnyAsync(x => x.Id == productId, ct))
            throw new NotFoundException("Không tìm thấy sản phẩm.");
        var row = await db.Set<StockLotProduct>().SingleOrDefaultAsync(x => x.ProductId == productId, ct);
        if (row == null)
            db.Add(row = new StockLotProduct { ProductId = productId });
        (row.TracksExpiry, row.ShelfLifeMinutes, row.UpdatedAt) = (dto.TracksExpiry, dto.ShelfLifeMinutes, time.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return new StockLotProductDto { TracksExpiry = row.TracksExpiry, ShelfLifeMinutes = row.ShelfLifeMinutes };
    }

    public async Task<List<StockLotDto>> ListAsync(int warehouseId, int? productVariantId, int? expiringWithinDays, CancellationToken ct = default)
    {
        if (!await warehouses.CanAsync(warehouseId, WarehouseAccess.View, ct) && !await operators.CanOperateAsync(warehouseId, ct))
            throw new ForbiddenException("Không có quyền xem kho này.");
        var now = time.GetUtcNow().UtcDateTime;
        var query = db.Set<StockLot>().AsNoTracking().Where(x => x.WarehouseId == warehouseId && x.Remaining > 0);
        if (productVariantId != null)
            query = query.Where(x => x.ProductVariantId == productVariantId);
        if (expiringWithinDays is { } days)
        {
            var until = now.AddDays(Math.Clamp(days, 0, 365));
            query = query.Where(x => x.ExpiresAt != null && x.ExpiresAt <= until);
        }
        var rows = await query.OrderBy(x => x.ExpiresAt == null).ThenBy(x => x.ExpiresAt).ThenBy(x => x.Id).Take(500)
            .Join(db.Set<ProductVariants>(), l => l.ProductVariantId, v => v.Id, (l, v) => new { l, v.SKU }).ToListAsync(ct);
        return rows.Select(x => StockLotRules.ToDto(x.l, x.SKU, now)).ToList();
    }
}

[ApiController]
public class StockLotsController(IStockLotService lots) : ControllerBase
{
    // Đánh dấu sản phẩm theo hạn sử dụng (+ thời gian dùng cho bán thành phẩm) — Admin
    [Authorize(Roles = "Admin")]
    [HttpPut("api/inventory/lots/products/{productId:int}")]
    [ProducesResponseType<StockLotProductDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetProduct(int productId, StockLotProductDto dto, CancellationToken ct) => Ok(await lots.SetProductAsync(productId, dto, ct));

    // 3a-2: quét hạn ngay (worker chạy mỗi giờ) → { alerted }
    [Authorize(Roles = "Admin")]
    [HttpPost("api/inventory/lots/expiry-check")]
    [ProducesResponseType<LotExpiryCheckDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ExpiryCheck([FromServices] IStockLotAlertService alerts, CancellationToken ct) =>
        Ok(new LotExpiryCheckDto(await alerts.CheckAsync(ct)));

    // 3a-2 LT5: người thao tác kho / quản lý cửa hàng của kho đổi hạn một lô (lý do bắt buộc, giữ hạn gốc)
    [Authorize]
    [HttpPost("api/inventory/lots/{lotId:int}/expiry")]
    [ProducesResponseType<StockLotDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeExpiry(int lotId, ChangeStockLotExpiryDto dto, [FromServices] IStockLotAlertService alerts, CancellationToken ct) =>
        Ok(await alerts.ChangeExpiryAsync(lotId, dto, ct));

    [Authorize]
    [HttpGet("api/inventory/lots/{lotId:int}/expiry-history")]
    [ProducesResponseType<List<StockLotExpiryChangeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ExpiryHistory(int lotId, [FromServices] IStockLotAlertService alerts, CancellationToken ct) =>
        Ok(await alerts.HistoryAsync(lotId, ct));

    // Lô còn hàng của một kho (FEFO); expiringWithinDays = sắp / đã hết hạn trong N ngày
    [Authorize]
    [HttpGet("api/inventory/lots")]
    [ProducesResponseType<List<StockLotDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] int warehouseId, [FromQuery] int? productVariantId, [FromQuery] int? expiringWithinDays, CancellationToken ct) =>
        Ok(await lots.ListAsync(warehouseId, productVariantId, expiringWithinDays, ct));
}

public static class StockLotsModule
{
    // Đăng ký SAU lõi kho: thay NoStockLots
    public static IServiceCollection AddStockLotsModule(this IServiceCollection services, bool workersEnabled = false)
    {
        services.AddScoped<IStockLotLedger, StockLotLedger>();
        services.AddScoped<IStockLotService, StockLotService>();
        services.AddScoped<IStockLotAlertService, StockLotAlertService>();
        if (workersEnabled) services.AddHostedService<StockLotAlertWorker>();
        return services;
    }
}

// Số lô vừa được cảnh báo sắp / đã hết hạn
public sealed record LotExpiryCheckDto(int Alerted);
