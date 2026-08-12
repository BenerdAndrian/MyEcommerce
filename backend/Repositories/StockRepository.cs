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

    public async Task<Stock?> GetStockByProductVariantIdAsync(int id)
    {
        var stock = await _dbSet.FirstOrDefaultAsync(x => x.ProductVariantID == id);
        if (stock == null) return null;
        return stock;
    }

    public async Task UpdateQuantityAsync(int stockId, int onHand)
    {
        var stock = await _dbSet.FirstOrDefaultAsync(x => x.StockID == stockId);
        stock?.OnHand += onHand;
    }

    public async Task UpdateReservedQuantityAsync(int stockId, int reservedQuantity)
    {
         var stock = await _dbSet.FirstOrDefaultAsync(x=>x.StockID == stockId);
         stock?.ReservedQuantity += reservedQuantity;
    }

    public async Task<List<Stock>?> GetProductVariantsByWarehouseAsync(int warehouseId)
    {
        var stocks = await _dbSet.Where(x => x.WarehouseID == warehouseId).ToListAsync();
        if (stocks == null) return null;
        return stocks;
    }
    public async Task<List<Stock>> GetAllProductVariantStocks(List<int> ids)
    {
       return await _dbSet.Where(x=>ids.Contains(x.ProductVariantID)).ToListAsync();

    }

    public async Task<List<Stock>> GetStockByWarehouseIdAsync(int warehouseId)
    {
        return await _dbSet.Where(x=>x.WarehouseID == warehouseId).ToListAsync();
    }
}