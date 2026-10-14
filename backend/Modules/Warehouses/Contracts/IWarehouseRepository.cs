using es;

public interface IWarehouseRepository
    : IBaseRepository<Warehouse>
{
    Task<List<Warehouse>> GetByWarehouseIds(List<int> warehouseIds);

    Task<List<Warehouse>> GetForCheckoutReconcileAsync(List<int> warehouseIds);

    Task<List<Warehouse>> GetActiveWarehouseAsync();
}
