using es;

public interface IInventoryService
{
    // =========================
    // QUERY
    // =========================

    Task<List<StockResponseDto>> GetAllAsync();
    Task<int> GetTotalAvailableQuantityFromAllWarehousesAsync(int productVariantId);
    Task<StockResponseDto> GetByIdAsync(int stockId);

    Task<List<StockResponseDto>> GetByProductVariantIdAsync(
        int productVariantId);

    Task<List<StockResponseDto>> GetByWarehouseIdAsync(
        int warehouseId);
    Task<bool> isAvailableQuantityFullfill(int productVariantID,int quantity);
    Task<List<OrderItemCommand>> isAvailableQuantityFullfillForEachOrderItem(List<OrderItemCommand> items);

    // =========================
    // INVENTORY OPERATIONS
    // =========================

    Task<StockResponseDto> ReceiveStockAsync(
        ReceiveInventoryDto dto);

    Task<StockResponseDto> AdjustStockAsync(
        AdjustInventoryDto dto);

    // Hàng trả đạt kiểm định nhập lại tồn bán được (policy 21). Không SaveChanges (transaction của caller).
    Task RestockReturnedAsync(int productVariantId, int warehouseId, int quantity, string reason);

    Task<StockResponseDto> ReserveStockAsync(
        ReserveInventoryDto dto);

    Task<StockResponseDto> ReleaseStockAsync(
        ReleaseInventoryDto dto);

    Task<StockResponseDto> SaleStockAsync(SaleInventoryDto dto);
    Task<List<InventoryChange>> CheckoutReconcile(
    List<InventoryReconcileInput> inputs);

    // Task<StockResponseDto> ReturnStockAsync(ReturnInventoryDto dto);
}

