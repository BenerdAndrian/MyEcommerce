using System.Linq.Expressions;
using ef;
using Microsoft.EntityFrameworkCore;

public class WarehouseShippingMethodRepository
    : BaseRepository<WarehouseShippingMethod>,
      IWarehouseShippingMethodRepository
{
    public WarehouseShippingMethodRepository(StoreDbContext context)
        : base(context)
    {
    }

    // Một điều kiện "phương thức dùng được" cho cả hai truy vấn: cả cấu hình kho lẫn phương thức đều active
    private static readonly Expression<Func<WarehouseShippingMethod, bool>> Eligible =
        x => x.IsActive && x.ShippingMethod.IsActive;

    public async Task<List<WarehouseShippingMethod>> GetEligibleMethodsByWarehouseId(
        int warehouseId)
    {
        return await _dbSet
            .AsNoTracking()
            .Include(x => x.ShippingMethod)
            .Where(x => x.WarehouseId == warehouseId)
            .Where(Eligible)
            .ToListAsync();
    }

    public async Task<HashSet<int>> GetWarehouseIdsWithEligibleMethodsAsync(IReadOnlyCollection<int> warehouseIds) =>
        (await _dbSet
            .AsNoTracking()
            .Where(x => warehouseIds.Contains(x.WarehouseId))
            .Where(Eligible)
            .Select(x => x.WarehouseId)
            .Distinct()
            .ToListAsync())
        .ToHashSet();
}
