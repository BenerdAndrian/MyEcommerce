using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class StockRepository
    : BaseRepository<Stock>, IStockRepository
{
    public StockRepository(StoreDbContext context)
        : base(context)
    {
    }
    public async Task<Stock?> GetStockAsync(int productVariantId, int warehouseId)
    {
        var stock = await _dbSet.FirstOrDefaultAsync(x=>x.ProductVariantID == productVariantId 
        && 
        x.WarehouseID == warehouseId);
        return stock;
    }

    public async Task<List<Stock?>> GetStockByProductVariantIdAsync(int id)
    {
        var stock = await _dbSet.Where(x => x.ProductVariantID == id).ToListAsync();
        return stock;
    }

    public async Task UpdateQuantityAsync(int stockId, int onHand)
    {
        var stock = await _dbSet.FirstOrDefaultAsync(x => x.Id == stockId);
        stock?.OnHand += onHand;
    }

    public async Task UpdateReservedQuantityAsync(int stockId, int reservedQuantity)
    {
         var stock = await _dbSet.FirstOrDefaultAsync(x=>x.Id == stockId);
         stock?.ReservedQuantity += reservedQuantity;
    }

    // Màn tồn kho theo kho: chỉ đọc, kèm phiên bản + sản phẩm + kho để hiện SKU / tên (trước không nạp → SKU, tên kho rỗng)
    public async Task<List<Stock>?> GetProductVariantsByWarehouseAsync(int warehouseId)
    {
        return await _dbSet.AsNoTracking()
            .Where(x => x.WarehouseID == warehouseId)
            .Include(x => x.ProductVariants).ThenInclude(x => x.Product)
            .Include(x => x.Warehouse)
            .OrderBy(x => x.ProductVariants.SKU)
            .ToListAsync();
    }
    // Màn tồn kho: mọi dòng tồn (warehouseIds null = mọi kho, Admin) kèm tên hàng + tên kho; lọc kho ngay trong truy vấn
    public async Task<List<Stock>> GetForViewAsync(IReadOnlyCollection<int>? warehouseIds)
    {
        var q = _dbSet.AsNoTracking();
        if (warehouseIds != null) q = q.Where(x => warehouseIds.Contains(x.WarehouseID));
        return await q
            .Include(x => x.ProductVariants).ThenInclude(x => x.Product)
            .Include(x => x.Warehouse)
            .OrderBy(x => x.WarehouseID).ThenBy(x => x.ProductVariants.SKU)
            .ToListAsync();
    }
    public async Task<List<Stock>> GetAllProductVariantStocks(List<int> ids)
    {
       // Chỉ đọc (lập phương án phân bổ / quà): không track, để lần giữ/trả tồn sau đó đọc giá trị mới từ DB
       return await _dbSet.AsNoTracking().Where(x=>ids.Contains(x.ProductVariantID)).ToListAsync();

    }

    public async Task<List<Stock>> GetStockByWarehouseIdAsync(int warehouseId)
    {
        return await _dbSet.Where(x=>x.WarehouseID == warehouseId).ToListAsync();
    }

  
}