using es;

public interface IInventoryService
{
    // =========================
    // QUERY
    // =========================

    Task<List<StockResponseDto>> GetAllAsync();

    Task<StockResponseDto> GetByIdAsync(int stockId);

    Task<StockResponseDto> GetByProductVariantIdAsync(
        int productVariantId);

    Task<List<StockResponseDto>> GetByWarehouseIdAsync(
        int warehouseId);
    Task<bool> isAvailableQuantityFullfill(int productVariantID,int quantity);
    Task<List<OrderItemDto>> isAvailableQuantityFullfillForEachOrderItem(List<OrderItemDto> items);

    // =========================
    // INVENTORY OPERATIONS
    // =========================

    Task<StockResponseDto> ReceiveStockAsync(
        ReceiveInventoryDto dto);

    Task<StockResponseDto> AdjustStockAsync(
        AdjustInventoryDto dto);

    Task<StockResponseDto> ReserveStockAsync(
        ReserveInventoryDto dto);

    Task<StockResponseDto> ReleaseStockAsync(
        ReleaseInventoryDto dto);

    Task<StockResponseDto> SaleStockAsync(SaleInventoryDto dto);

    // Task<StockResponseDto> ReturnStockAsync(ReturnInventoryDto dto);
}

