using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class WarehouseRepository
    : BaseRepository<Warehouse>, IWarehouseRepository
{
    public WarehouseRepository(StoreDbContext context)
        : base(context)
    {}
        
    // Kèm tỉnh/phường/quốc gia: địa chỉ gửi của kho dùng để báo giá carrier (GHN cần phường/tỉnh của kho)
    public async Task<List<Warehouse>> GetByWarehouseIds(List<int> warehouseIds)
    {
        return await _dbSet
            .Include(x => x.Province)
            .Include(x => x.Ward)
            .Include(x => x.Country)
            .Where(x => warehouseIds.Contains(x.Id))
            .ToListAsync();
    }

    public async Task<List<Warehouse>> GetAllWithLocationAsync() =>
        await WithLocation().OrderBy(x => x.Id).ToListAsync();

    public async Task<Warehouse?> GetWithLocationAsync(int id) =>
        await WithLocation().FirstOrDefaultAsync(x => x.Id == id);

    private IQueryable<Warehouse> WithLocation() =>
        _dbSet.AsNoTracking()
            .Include(x => x.Province)
            .Include(x => x.Ward)
            .Include(x => x.Country);

    public async Task<List<Warehouse>> GetActiveWarehouseAsync()
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x => x.IsActive)
            .ToListAsync();
    }
}
