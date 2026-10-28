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
    Task RestockReturnedAsync(int productVariantId, int warehouseId, int quantity, string reason, int? orderId = null);

    Task<StockResponseDto> ReserveStockAsync(
        ReserveInventoryDto dto);

    Task<StockResponseDto> ReleaseStockAsync(
        ReleaseInventoryDto dto);

    Task<StockResponseDto> SaleStockAsync(SaleInventoryDto dto);

    // s15v điều chuyển (không SaveChanges, transaction của caller): xuất = trừ phần đã giữ + tồn kho đi; nhập = cộng tồn kho đến.
    // Giá vốn bình quân theo variant không đổi (hàng đang chuyển vẫn tính vào tồn toàn hệ thống); sổ ghi giá bình quân hiện tại.
    Task TransferOutAsync(int productVariantId, int warehouseId, int quantity, int transferId, string reason);
    Task TransferInAsync(int productVariantId, int warehouseId, int quantity, int transferId, string reason);

    // Task<StockResponseDto> ReturnStockAsync(ReturnInventoryDto dto);
}

