using ef;
using Microsoft.EntityFrameworkCore;

// Realtime R3 (design/realtime.md RT2 a, RT7, RT1 c; user duyệt 2026-10-31): trang đơn / thanh toán / đổi trả của khách đã đăng nhập
// và quầy nhận hàng tải lại khi đơn đổi. Nghe sự kiện outbox có sẵn (mọi đường đổi trạng thái / thanh toán / hoàn tiền / yêu cầu hủy / đổi trả
// đều phát sự kiện) → một chỗ, không phải gắn vào từng luồng. ⚙️ Outbox: chắc chắn tới (at-least-once), trễ theo chu kỳ dispatcher (vài giây);
// gợi ý lặp lại vô hại (chỉ là "tải lại").
public sealed class OrderRealtimeHints(StoreDbContext db, IStoreScreens screens) :
    IDomainEventHandler<OrderPlaced>, IDomainEventHandler<OrderStatusChanged>, IDomainEventHandler<OrderPaymentStatusChanged>,
    IDomainEventHandler<RefundObligationCreated>, IDomainEventHandler<RefundStatusChanged>,
    IDomainEventHandler<CancelRequestSubmitted>, IDomainEventHandler<CancelRequestStateChanged>,
    IDomainEventHandler<AfterSaleRequested>, IDomainEventHandler<AfterSaleStatusChanged>
{
    public Task HandleAsync(OrderPlaced e, CancellationToken cancellationToken) => OrderAsync(e.OrderId, cancellationToken);
    public Task HandleAsync(OrderStatusChanged e, CancellationToken cancellationToken) => OrderAsync(e.OrderId, cancellationToken);
    public Task HandleAsync(OrderPaymentStatusChanged e, CancellationToken cancellationToken) => OrderAsync(e.OrderId, cancellationToken);
    public Task HandleAsync(RefundObligationCreated e, CancellationToken cancellationToken) => OrderAsync(e.OrderId, cancellationToken);
    public Task HandleAsync(RefundStatusChanged e, CancellationToken cancellationToken) => OrderAsync(e.OrderId, cancellationToken);
    public Task HandleAsync(CancelRequestSubmitted e, CancellationToken cancellationToken) => OrderAsync(e.OrderId, cancellationToken);
    public Task HandleAsync(CancelRequestStateChanged e, CancellationToken cancellationToken) => OrderAsync(e.OrderId, cancellationToken);
    public Task HandleAsync(AfterSaleRequested e, CancellationToken cancellationToken) => AfterSaleAsync(e.AfterSaleId, cancellationToken);
    public Task HandleAsync(AfterSaleStatusChanged e, CancellationToken cancellationToken) => AfterSaleAsync(e.AfterSaleId, cancellationToken);

    // Khách của đơn → "changed" { entity: "order", id }; đơn nhận tại cửa hàng → quầy nhận hàng (pickup/pickupOrder)
    private async Task OrderAsync(int orderId, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().Where(x => x.Id == orderId).Select(x => new { x.UserID, x.PickupStoreId }).SingleOrDefaultAsync(ct);
        if (order == null)
            return;
        if (order.UserID is { } userId)
            await screens.ShopperChangedAsync(userId, "order", orderId);
        if (order.PickupStoreId is { } storeId)
            await screens.ChangedAsync(storeId, StoreScreenTopics.Pickup, "pickupOrder", orderId);
    }

    private async Task AfterSaleAsync(int afterSaleId, CancellationToken ct)
    {
        var row = await db.Set<AfterSales>().AsNoTracking().Where(x => x.Id == afterSaleId).Select(x => new { x.OrderId, x.UserId }).SingleOrDefaultAsync(ct);
        if (row?.UserId is not { } userId)
            return;   // khách vãng lai trả tại quầy: không có tài khoản để đẩy
        await screens.ShopperChangedAsync(userId, "afterSale", afterSaleId);
        await screens.ShopperChangedAsync(userId, "order", row.OrderId);
    }
}
