using ef;
using Microsoft.EntityFrameworkCore;

public class OrderWarehouseShipmentRepository
    : BaseRepository<OrderWarehouseShipment>, IOrderWarehouseShipmentRepository
{
    public OrderWarehouseShipmentRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<OrderWarehouseShipment>> GetByOrderIdAsync(int orderId)
    {
        return await _dbSet
            .Include(x => x.Parcels)
                .ThenInclude(p => p.ParcelItems)
            .Where(x=>x.OrderWarehouse.OrderId == orderId)
            .ToListAsync();
    }

    public async Task<OrderWarehouseShipment> GetReturnShipmentByAfterSaleAsync(int aftersaleId, int warehouseId)
    {
        return await _dbSet.FirstAsync(x=>x.AftersaleId != null && x.AftersaleId == aftersaleId && x.OrderWarehouse.WarehouseId == warehouseId && x.Aftersale.AfterSaleType
        == AfterSaleType.Return);
    }

    public async Task<List<OrderWarehouseShipment>>
    GetDeliveryShipmentsByAfterSaleIdAsync(
        int afterSaleId)
{
    return await _dbSet
        .Where(x =>
            x.AftersaleId == afterSaleId &&
            x.ShippingType == ShippingType.DeliveryShipment)
        .Include(x => x.OrderWarehouse)
            .ThenInclude(x => x.Warehouse)
        .Include(x => x.Parcels)
            .ThenInclude(x => x.ParcelItems)
        .AsNoTracking()
        .ToListAsync();
}

    public async Task<List<OrderWarehouseShipment>> GetByOrderWarehouseIdAsync(
        int orderWarehouseId,
        CancellationToken cancellationToken = default)
    {
        return await _dbSet
            .Where(x => x.OrderWarehouseId == orderWarehouseId)
            .ToListAsync(cancellationToken);
    }
}
