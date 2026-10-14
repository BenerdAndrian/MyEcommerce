using ef;
using Microsoft.EntityFrameworkCore;

public class PackingRepository : IPackingRepository
{
    private readonly StoreDbContext _context;

    public PackingRepository(StoreDbContext context)
    {
        _context = context;
    }

    public async Task<OrderWarehouse?> GetOrderWarehouseAsync(
        int orderWarehouseId,
        CancellationToken cancellationToken)
    {
        return await _context.Set<OrderWarehouse>()
            .Include(x => x.Order)
            .Include(x => x.Warehouse)
            .Include(x => x.Items)
                .ThenInclude(x => x.OrderItem)
                    .ThenInclude(x => x.ProductVariants)
                        .ThenInclude(x => x.Product)
            .Include(x => x.Shipments)
                .ThenInclude(x => x.Parcels)
                    .ThenInclude(x => x.ParcelItems)
                        .ThenInclude(x => x.ProductVariant)
                            .ThenInclude(x => x.Product)
            .AsSplitQuery()
            .FirstOrDefaultAsync(
                x => x.Id == orderWarehouseId,
                cancellationToken);
    }

    public Task<OrderWarehouse?> GetOrderWarehouseForPackingAsync(
        int orderWarehouseId,
        CancellationToken cancellationToken)
    {
        return GetOrderWarehouseAsync(orderWarehouseId, cancellationToken);
    }

    public async Task<bool> TryClaimLabelPurchaseAsync(
        int orderWarehouseShipmentId,
        CancellationToken cancellationToken)
    {
        var claimed = await _context.Set<OrderWarehouseShipment>()
            .Where(x =>
                x.Id == orderWarehouseShipmentId &&
                x.LabelPurchaseStatus != LabelPurchaseStatus.Purchased &&
                x.LabelPurchaseStatus != LabelPurchaseStatus.PurchaseInProgress &&
                // Shipment/đơn vừa bị hủy (entity caller đã load có thể cũ): không mua label. Điều kiện trên
                // cột của chính dòng được UPDATE: nếu lệnh hủy đang giữ khóa dòng này, câu lệnh chờ rồi
                // xét lại trên giá trị đã commit (Cancelled) → không claim.
                x.Status != OrderWarehouseShipmentStatus.Cancelled &&
                x.OrderWarehouse.Order.OrderFulfillmentStatus != OrderFulfillmentStatus.Cancelled)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LabelPurchaseStatus, LabelPurchaseStatus.PurchaseInProgress)
                    .SetProperty(x => x.UpdatedAt, DateTime.UtcNow),
                cancellationToken);

        return claimed == 1;
    }

    public async Task ReleaseLabelPurchaseClaimAsync(
        int orderWarehouseShipmentId,
        LabelPurchaseStatus releaseTo,
        CancellationToken cancellationToken)
    {
        await _context.Set<OrderWarehouseShipment>()
            .Where(x =>
                x.Id == orderWarehouseShipmentId &&
                x.LabelPurchaseStatus == LabelPurchaseStatus.PurchaseInProgress)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LabelPurchaseStatus, releaseTo)
                    .SetProperty(x => x.UpdatedAt, DateTime.UtcNow),
                cancellationToken);
    }

    public async Task<OrderWarehouseShipment?> GetShipmentForPackingAsync(
        int orderWarehouseShipmentId,
        CancellationToken cancellationToken)
    {
        return await _context.Set<OrderWarehouseShipment>()
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Order)
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Items)
                    .ThenInclude(x => x.OrderItem)
                        .ThenInclude(x => x.ProductVariants)
                            .ThenInclude(x => x.Product)
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Warehouse)
                    .ThenInclude(x => x.Country)
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Warehouse)
                    .ThenInclude(x => x.Province)
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Warehouse)
                    .ThenInclude(x => x.Ward)
            .Include(x => x.Parcels)
                .ThenInclude(x => x.ParcelItems)
                    .ThenInclude(x => x.ProductVariant)
                        .ThenInclude(x => x.Product)
            .Include(x => x.Parcels)
                .ThenInclude(x => x.ParcelItems)
                    .ThenInclude(x => x.OrderWarehouseItem)
            .AsSplitQuery()
            .FirstOrDefaultAsync(
                x => x.Id == orderWarehouseShipmentId,
                cancellationToken);
    }

    public async Task<es.Order?> GetOrderForStatusRecalculationAsync(
        int orderId,
        CancellationToken cancellationToken)
    {
        return await _context.Set<es.Order>()
            .Include(x => x.OrderWarehouses)
                .ThenInclude(x => x.Shipments)
                    .ThenInclude(x => x.Parcels)
            .AsSplitQuery()
            .FirstOrDefaultAsync(
                x => x.Id == orderId,
                cancellationToken);
    }

    public void RemoveParcel(Parcel parcel)
    {
        _context.Set<Parcel>().Remove(parcel);
    }

    public void RemoveParcelItem(ParcelItem parcelItem)
    {
        _context.Set<ParcelItem>().Remove(parcelItem);
    }

    public void RemoveParcelProvider(
        OrderWarehouseShipmentParcelProvider parcelProvider)
    {
        _context.Set<OrderWarehouseShipmentParcelProvider>()
            .Remove(parcelProvider);
    }
}
