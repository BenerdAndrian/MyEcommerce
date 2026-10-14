using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class WarehouseRepository
    : BaseRepository<Warehouse>, IWarehouseRepository
{
    public WarehouseRepository(StoreDbContext context)
        : base(context)
    {}
        
        public async Task<List<Warehouse>> GetByWarehouseIds(List<int> warehouseIds)
    {
        return await _dbSet.Where(x=>warehouseIds.Contains(x.Id)).ToListAsync();
    }

    public async Task<List<Warehouse>> GetForCheckoutReconcileAsync(List<int> warehouseIds)
    {
        if (warehouseIds.Count == 0)
            return [];

        return await _dbSet
            .AsNoTracking()
            .Where(x => warehouseIds.Contains(x.Id))
            .ToListAsync();
    }

    public async Task<List<Warehouse>> GetActiveWarehouseAsync()
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x => x.IsActive)
            .ToListAsync();
    }
}
