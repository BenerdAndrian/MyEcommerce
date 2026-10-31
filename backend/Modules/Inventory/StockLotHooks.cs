using es;

// F&B bước 3a (design/food-step3.md LT0–LT8, user duyệt 2026-10-31): điểm mở rộng lô + hạn sử dụng của lõi kho.
// Lõi (InventoryService) gọi sau MỖI lần đổi OnHand và trước khi giữ hàng. Mặc định "không có lô" → kho chạy đúng như cũ (shop nhỏ).
// Module tùy chọn StockLots (Modules/Inventory/Lots, AddStockLotsModule) thay bằng bản thật — chỉ tác động khi bật công tắc shop
// Inventory.LotTrackingEnabled VÀ sản phẩm được đánh dấu theo hạn.

// ExpiresAt: hạn của hàng nhập (phiếu nhập, mua nhanh, tồn đầu, điều chỉnh); ExpiredFirst: xuất lô hết hạn trước (hủy hàng, kiểm kê thiếu)
public sealed record StockLotHint(DateTime? ExpiresAt = null, bool ExpiredFirst = false)
{
    public static readonly StockLotHint None = new();
}

public interface IStockLotLedger
{
    // signedQuantity > 0: nhập vào lô (theo hạn / lô gốc); < 0: xuất theo FEFO. entry = bút toán sổ kho cùng lần (chưa lưu, cùng transaction)
    Task ApplyAsync(Stock stock, InventoryTransaction entry, int signedQuantity, StockLotHint hint);
    // Trước khi giữ hàng: phần CÒN HẠN đủ cho thêm quantity (LT5: không nhận đơn bằng hàng hết hạn)
    Task EnsureReservableAsync(Stock stock, int quantity);
    // Trong các hàng này, hàng nào đang theo lô (shop bật + sản phẩm theo hạn) — kiểm kê thừa cần hạn (KK5)
    Task<IReadOnlySet<int>> ExpiryTrackedAsync(IReadOnlyCollection<int> productVariantIds);
    // Lượng đã hết hạn còn tồn theo hàng tại kho (chỉ hàng đang theo lô) — số phần hiển thị bỏ phần này
    Task<IReadOnlyDictionary<int, int>> ExpiredQuantitiesAsync(int warehouseId, IReadOnlyCollection<int> productVariantIds);
}

public sealed class NoStockLots : IStockLotLedger
{
    public Task ApplyAsync(Stock stock, InventoryTransaction entry, int signedQuantity, StockLotHint hint) => Task.CompletedTask;
    public Task EnsureReservableAsync(Stock stock, int quantity) => Task.CompletedTask;
    public Task<IReadOnlySet<int>> ExpiryTrackedAsync(IReadOnlyCollection<int> productVariantIds) => Task.FromResult<IReadOnlySet<int>>(new HashSet<int>());
    public Task<IReadOnlyDictionary<int, int>> ExpiredQuantitiesAsync(int warehouseId, IReadOnlyCollection<int> productVariantIds) =>
        Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>());
}
