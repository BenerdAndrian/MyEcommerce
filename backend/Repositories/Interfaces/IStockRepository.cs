using es;

public interface IStockRepository
    : IBaseRepository<Stock>
{
  public Task<Stock?> GetStockByProductVariantIdAsync(int id);
  public Task UpdateQuantityAsync(int stockId, int quantity);
  public Task UpdateReservedQuantityAsync(int stockId,int reservedQuantity);

  public Task<Stock?> GetStockAsync(int productVariantId, int warehouseId);
  
  public Task<List<Stock>?> GetProductVariantsByWarehouseAsync(int warehouseId);
}