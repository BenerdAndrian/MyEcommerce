using es;

public interface IWarehouseRepository
    : IBaseRepository<Warehouse>
{
 Task<List<Warehouse>> GetByWarehouseIds(List<int> warehouseIds);
}