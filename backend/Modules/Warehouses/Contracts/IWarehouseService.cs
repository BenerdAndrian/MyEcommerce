public interface IWarehouseService
{
    Task<List<WarehouseResponseDto>> GetAllAsync();

    Task<WarehouseResponseDto> GetByIdAsync(int id);

    Task<WarehouseResponseDto> CreateAsync(
        CreateWarehouseDto dto);

    Task<WarehouseResponseDto> UpdateAsync(
        int id,
        UpdateWarehouseDto dto);
    Task<List<WarehouseDistance>> FindNearestWarehousesAsync(
    WarehouseSelectionRequest request);

    Task DeleteAsync(int id);
     Task<List<WarehouseChange>> CheckoutReconcile(
        List<WarehouseReconcileInput> inputs);
}