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
        return await _dbSet.Where(x=>warehouseIds.Contains(x.WarehouseID)).ToListAsync();
    }
    
}