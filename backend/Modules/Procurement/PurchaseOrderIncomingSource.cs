using ef;
using Microsoft.EntityFrameworkCore;

// s15v HH2: PO đã phát hành / nhận một phần về kho này, phần còn chưa nhận, kèm ngày dự kiến của PO (IIncomingStockSource)
public sealed class PurchaseOrderIncomingStockSource(StoreDbContext db) : IIncomingStockSource
{
    public async Task<List<IncomingStock>> IncomingAsync(int warehouseId, int variantId, CancellationToken ct = default) =>
        (await (from po in db.Set<PurchaseOrder>().AsNoTracking()
                join l in db.Set<PurchaseOrderLine>() on po.Id equals l.PurchaseOrderId
                where po.WarehouseId == warehouseId && l.ProductVariantId == variantId && l.OrderedQty > l.ReceivedQty
                      && (po.Status == PurchaseOrderStatus.Issued || po.Status == PurchaseOrderStatus.PartiallyReceived)
                select new { po.Id, po.ExpectedAt, Remaining = l.OrderedQty - l.ReceivedQty })
            .ToListAsync(ct))
        .Select(x => new IncomingStock(IncomingStockKind.PurchaseOrder, x.Id, x.Remaining, x.ExpectedAt, false))
        .ToList();
}
