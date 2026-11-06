using es;

public interface IInventoryService
{
    // =========================
    // QUERY
    // =========================

    Task<List<StockResponseDto>> GetAllAsync();
    Task<int> GetTotalAvailableQuantityFromAllWarehousesAsync(int productVariantId);
    Task<StockResponseDto> GetByIdAsync(int stockId);

    // Lịch sử nhập / xuất của một dòng tồn, mới nhất trước (tối đa StockMovementDto.MaxTake)
    Task<List<StockMovementDto>> GetMovementsAsync(int stockId, int take);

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

    // s15v KS1 (không SaveChanges, transaction của caller): chuyển đổi tồn 1 : 1 tại một kho — nguồn −quantity (chỉ phần còn trống:
    // không lấy hàng đã giữ cho đơn), đích +quantity với giá vốn = giá nguồn + làm thêm (bình quân liên hoàn). Trả giá vốn nguồn lúc chuyển.
    Task<decimal?> ConvertStockAsync(int fromVariantId, int toVariantId, int warehouseId, int quantity, decimal? extraUnitCost, int conversionId, string reason);

    // s15v F&B (không SaveChanges): món làm khi gọi trừ / trả nguyên liệu theo snapshot định lượng của dòng đơn; số đã bán tính cho món
    Task SellIngredientsAsync(int dishVariantId, int dishQuantity, int warehouseId, IReadOnlyCollection<(int IngredientVariantId, int Quantity)> ingredients,
        int orderId);
    Task RestockIngredientsAsync(int dishVariantId, int dishQuantity, int warehouseId, IReadOnlyCollection<(int IngredientVariantId, int Quantity)> ingredients,
        string reason, int orderId);

    // s15v F&B 1c (không SaveChanges): hủy hàng khỏi phần CÒN TRỐNG của kho (không lấy hàng đã giữ cho đơn), sổ WriteOff theo phiếu,
    // giá vốn bình quân lúc hủy (trả về; null = chưa có giá vốn). Bình quân không đổi; không đổi số đã bán.
    Task<decimal?> WriteOffAsync(int productVariantId, int warehouseId, int quantity, int writeOffId, string reason);

    // s15v F&B 2a (không SaveChanges): nấu mẻ — xuất khỏi phần còn trống theo giá vốn bình quân (trả về giá; null = chưa có),
    // nhập thành phẩm như một lần nhập có giá (bình quân liên hoàn; unitCost null = giữ bình quân) → giá ghi sổ
    Task<decimal?> ProductionConsumeAsync(int productVariantId, int warehouseId, int quantity, int productionId, string reason);
    Task<decimal?> ProductionOutputAsync(int productVariantId, int warehouseId, int quantity, decimal? unitCost, int productionId, string reason);

    // s15v F&B 3b (không SaveChanges): ghi chênh lệch phiếu kiểm kê đã duyệt vào tồn hiện tại. delta < 0 = hao hụt (lô hết hạn trước,
    // không xuống dưới phần đang giữ cho đơn → 409); > 0 = kiểm kê thừa (expiresAt cho hàng theo hạn). Giá vốn bình quân không đổi → giá ghi sổ.
    // 3b-2 lotTargets: chênh lệch theo từng lô (delta = 0 vẫn ghi được khi chỉ chuyển giữa các lô)
    Task<decimal?> StocktakeAdjustAsync(int productVariantId, int warehouseId, int delta, int stocktakeId, string reason, DateTime? expiresAt,
        IReadOnlyList<StockLotTarget>? lotTargets = null);

    // Task<StockResponseDto> ReturnStockAsync(ReturnInventoryDto dto);
}

