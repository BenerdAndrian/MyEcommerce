using es;

public interface IStockRepository
    : IBaseRepository<Stock>
{
  public Task<List<Stock?>> GetStockByProductVariantIdAsync(int id);
  public Task UpdateQuantityAsync(int stockId, int quantity);
  public Task UpdateReservedQuantityAsync(int stockId,int reservedQuantity);

  public Task<Stock?> GetStockAsync(int productVariantId, int warehouseId);

  public Task<List<Stock>> GetAllProductVariantStocks(List<int> itemids);

  public Task<List<Stock>> GetStockByWarehouseIdAsync(int warehouseId);
  
  public Task<List<Stock>?> GetProductVariantsByWarehouseAsync(int warehouseId);
  public Task<List<Stock>> GetForViewAsync(IReadOnlyCollection<int>? warehouseIds);
  public Task<Stock?> GetForViewByIdAsync(int stockId);
  public Task<List<Stock>> GetForViewByVariantAsync(int productVariantId);
}