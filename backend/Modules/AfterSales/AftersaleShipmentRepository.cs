using ef;
using Microsoft.EntityFrameworkCore;

public class AfterSaleShipmentRepository
    : BaseRepository<AfterSaleShipment>, IAfterSaleShipmentRepository
{
    public AfterSaleShipmentRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<AfterSaleShipment>> GetByAfterSaleIdAsync(
        int afterSaleId,
        CancellationToken cancellationToken = default)
    {
        return await _dbSet
            .Where(x => x.AfterSaleId == afterSaleId)
            .Include(x => x.OrderWarehouseShipment)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<AfterSaleShipment>>
        GetByOrderWarehouseShipmentIdAsync(
            int orderWarehouseShipmentId,
            CancellationToken cancellationToken = default)
    {
        return await _dbSet
            .Where(x =>
                x.OrderWarehouseShipmentId == orderWarehouseShipmentId)
            .Include(x => x.AfterSale)
            .ToListAsync(cancellationToken);
    }

  public async Task<List<AfterSaleShipment>> GetDeliveryShipmentsByAfterSaleIdAsync(
    int afterSaleId)
{
    return await _dbSet
        .Where(x =>
            x.AfterSaleId == afterSaleId &&
            x.ShippingType == ShippingType.DeliveryShipment)
        .Include(x => x.OrderWarehouseShipment)
            .ThenInclude(x => x.Parcels)
                .ThenInclude(x => x.ParcelItems)
        .ToListAsync();
}
}