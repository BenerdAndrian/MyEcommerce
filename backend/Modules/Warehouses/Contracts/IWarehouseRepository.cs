using es;

public interface IWarehouseRepository
    : IBaseRepository<Warehouse>
{
    Task<List<Warehouse>> GetByWarehouseIds(List<int> warehouseIds);

    Task<List<Warehouse>> GetActiveWarehouseAsync();

    // Kèm tỉnh/phường/quốc gia cho DTO (thiếu Include thì tên địa danh luôn null)
    Task<List<Warehouse>> GetAllWithLocationAsync();

    Task<Warehouse?> GetWithLocationAsync(int id);
}
