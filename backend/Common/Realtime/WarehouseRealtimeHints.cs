using ef;
using es;
using Microsoft.EntityFrameworkCore;

// 2026-11-05 (user: "thêm đẩy cho màn kho"): màn của nhân viên kho + Admin tải lại ngay khi việc của kho đổi — hàng đợi đóng gói,
// trạng thái hãng của kiện, đổi / trả, điều chuyển, yêu cầu bổ sung hàng. Cùng cách với OrderRealtimeHints: nghe sự kiện outbox
// có sẵn (một chỗ, không gắn vào từng luồng), gửi gợi ý "changed" { entity, id } không chứa dữ liệu tới nhân viên được phân công
// vào kho liên quan + Admin; màn hình tải lại qua REST (quyền vẫn do REST kiểm). ⚙️ Outbox: chắc chắn tới, trễ vài giây; gợi ý
// lặp vô hại. Gói không bật Realtime: IStoreScreenPush mặc định không gửi gì.
public sealed class WarehouseRealtimeHints(StoreDbContext db, IStoreScreens screens, INotificationRecipients recipients) :
    IDomainEventHandler<OrderStatusChanged>, IDomainEventHandler<ShipmentTrackingRecorded>,
    IDomainEventHandler<AfterSaleRequested>, IDomainEventHandler<AfterSaleStatusChanged>, IDomainEventHandler<AfterSaleInspected>,
    IDomainEventHandler<AfterSaleReturnReceived>, IDomainEventHandler<AfterSaleReadyToShip>, IDomainEventHandler<AfterSalePaymentRequired>,
    IDomainEventHandler<StockTransferChanged>, IDomainEventHandler<ReplenishmentChanged>
{
    // Tên thực thể gửi cho màn kho (frontend realtime-events.ts ánh xạ sang dữ liệu cần tải lại)
    public const string WarehouseOrder = "warehouseOrder";
    public const string Shipment = "shipment";
    public const string AfterSale = "afterSale";
    public const string StockTransfer = "stockTransfer";
    public const string Replenishment = "replenishment";

    // Đơn đổi trạng thái (xác nhận, đóng gói, mua nhãn, hãng lấy / giao…) → hàng đợi + trang đóng gói của các kho trong đơn
    public async Task HandleAsync(OrderStatusChanged e, CancellationToken ct)
    {
        var warehouses = await db.Set<OrderWarehouse>().AsNoTracking().Where(x => x.OrderId == e.OrderId)
            .Select(x => x.WarehouseId).Distinct().ToListAsync(ct);
        await SendAsync(warehouses, WarehouseOrder, e.OrderId, ct);
    }

    // Dòng hành trình hãng mới (kể cả chặng không đổi trạng thái: storing, sorting…) → khung "Trạng thái hãng" + hàng đợi
    public async Task HandleAsync(ShipmentTrackingRecorded e, CancellationToken ct)
    {
        var users = await UsersAsync([e.WarehouseId], ct);
        await screens.UsersChangedAsync(users, Shipment, e.ShipmentId);
        await screens.UsersChangedAsync(users, WarehouseOrder, e.OrderId);
    }

    public Task HandleAsync(AfterSaleRequested e, CancellationToken ct) => AfterSaleAsync(e.AfterSaleId, ct);
    public Task HandleAsync(AfterSaleStatusChanged e, CancellationToken ct) => AfterSaleAsync(e.AfterSaleId, ct);
    public Task HandleAsync(AfterSaleInspected e, CancellationToken ct) => AfterSaleAsync(e.AfterSaleId, ct);
    public Task HandleAsync(AfterSaleReturnReceived e, CancellationToken ct) => AfterSaleAsync(e.AfterSaleId, ct);
    public Task HandleAsync(AfterSaleReadyToShip e, CancellationToken ct) => AfterSaleAsync(e.AfterSaleId, ct);
    public Task HandleAsync(AfterSalePaymentRequired e, CancellationToken ct) => AfterSaleAsync(e.AfterSaleId, ct);

    public async Task HandleAsync(StockTransferChanged e, CancellationToken ct)
    {
        var transfer = await db.Set<StockTransfer>().AsNoTracking().Where(x => x.Id == e.TransferId)
            .Select(x => new { x.FromWarehouseId, x.ToWarehouseId }).SingleOrDefaultAsync(ct);
        if (transfer != null)
            await SendAsync([transfer.FromWarehouseId, transfer.ToWarehouseId], StockTransfer, e.TransferId, ct);
    }

    public async Task HandleAsync(ReplenishmentChanged e, CancellationToken ct)
    {
        var warehouseId = await db.Set<ReplenishmentRequest>().AsNoTracking().Where(x => x.Id == e.RequestId)
            .Select(x => (int?)x.WarehouseId).SingleOrDefaultAsync(ct);
        if (warehouseId is { } id)
            await SendAsync([id], Replenishment, e.RequestId, ct);
    }

    // Kho của đổi / trả = kho nhận hàng trả; chưa chọn thì các kho của đơn (cùng phạm vi IWarehouseScope.CanAccessAfterSaleAsync)
    private async Task AfterSaleAsync(int afterSaleId, CancellationToken ct)
    {
        var row = await db.Set<AfterSales>().AsNoTracking().Where(x => x.Id == afterSaleId)
            .Select(x => new { x.OrderId, x.OptedWarehouseId }).SingleOrDefaultAsync(ct);
        if (row == null)
            return;
        List<int> warehouses = row.OptedWarehouseId is { } opted
            ? [opted]
            : await db.Set<OrderWarehouse>().AsNoTracking().Where(x => x.OrderId == row.OrderId).Select(x => x.WarehouseId).Distinct().ToListAsync(ct);
        await SendAsync(warehouses, AfterSale, afterSaleId, ct);
    }

    private async Task SendAsync(IReadOnlyCollection<int> warehouseIds, string entity, int id, CancellationToken ct) =>
        await screens.UsersChangedAsync(await UsersAsync(warehouseIds, ct), entity, id);

    // Nhân viên kho được phân công vào các kho này + mọi Admin (xem mọi kho)
    private async Task<List<int>> UsersAsync(IReadOnlyCollection<int> warehouseIds, CancellationToken ct) =>
        (await recipients.WarehouseStaffAsync(warehouseIds, ct)).Union(await recipients.AdminsAsync(ct)).Distinct().OrderBy(x => x).ToList();
}
