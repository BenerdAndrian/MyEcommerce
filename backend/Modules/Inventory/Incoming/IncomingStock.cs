using ef;
using Microsoft.EntityFrameworkCore;

// s15v HH2 (design/store-fulfilment.md §10.3): "hàng nào đang về kho X, khi nào?" — để quầy hẹn khách ngày quay lại. Điểm mở rộng: mỗi nguồn hàng
// về (điều chuyển — Inventory, PO — Procurement, sau này đơn sản xuất…) cài một IIncomingStockSource; nơi dùng gộp tất cả, không đọc bảng của module khác.
public enum IncomingStockKind
{
    Transfer = 0,
    PurchaseOrder = 1
}

// ExpectedAt null = chưa biết ngày (vd. điều chuyển đã duyệt, chưa xuất); InTransit = hàng đã rời nơi gửi
public sealed record IncomingStock(IncomingStockKind Kind, int ReferenceId, int Quantity, DateTime? ExpectedAt, bool InTransit);

public interface IIncomingStockSource
{
    Task<List<IncomingStock>> IncomingAsync(int warehouseId, int variantId, CancellationToken ct = default);
}

public static class IncomingStockRules
{
    // Ngày gợi ý hẹn khách: ngày dự kiến sớm nhất của các nguồn có ngày; chỉ có hàng đang chuyển chưa ngày → sau defaultTransitDays; không có gì → null
    public static DateTime? SuggestedDate(IReadOnlyCollection<IncomingStock> incoming, DateTime now, int defaultTransitDays)
    {
        var dated = incoming.Where(x => x.ExpectedAt != null).Select(x => x.ExpectedAt!.Value).ToList();
        if (dated.Count > 0)
            return dated.Min() < now ? now.Date.AddDays(1) : dated.Min();
        return incoming.Any(x => x.InTransit) ? now.Date.AddDays(Math.Max(1, defaultTransitDays)) : null;
    }
}

// Điều chuyển tới kho: đã duyệt (chưa xuất) hoặc đang chuyển, phần còn chưa nhận
public sealed class TransferIncomingStockSource(StoreDbContext db) : IIncomingStockSource
{
    public async Task<List<IncomingStock>> IncomingAsync(int warehouseId, int variantId, CancellationToken ct = default) =>
        (await (from t in db.Set<StockTransfer>().AsNoTracking()
                join l in db.Set<StockTransferLine>() on t.Id equals l.StockTransferId
                where t.ToWarehouseId == warehouseId && l.ProductVariantId == variantId
                      && (t.Status == StockTransferStatus.Approved || t.Status == StockTransferStatus.Shipped)
                select new { t.Id, t.Status, l.Quantity, l.ShippedQuantity, l.ReceivedQuantity, l.LostQuantity })
            .ToListAsync(ct))
        .Select(x => x.Status == StockTransferStatus.Shipped
            ? new IncomingStock(IncomingStockKind.Transfer, x.Id, x.ShippedQuantity - x.ReceivedQuantity - x.LostQuantity, null, true)
            : new IncomingStock(IncomingStockKind.Transfer, x.Id, x.Quantity, null, false))
        .Where(x => x.Quantity > 0)
        .ToList();
}
