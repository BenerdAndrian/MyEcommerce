using es;

// Tồn kho cộng thêm khi LẬP phương án phân bổ: hàng chính đơn này đang giữ ở từng kho. Đổi địa chỉ lập phương án
// (gọi carrier qua HTTP) TRƯỚC transaction/khóa đơn, lúc tồn cũ chưa trả → phải coi phần đơn đang giữ là dùng được.
// Chỉ dùng để lập kế hoạch; giữ tồn thật vẫn được kiểm lại trong transaction (InventoryService.ReserveStockAsync).
public sealed class StockCredit
{
    public static readonly StockCredit None = new([]);

    private readonly IReadOnlyDictionary<(int WarehouseId, int ProductVariantId), int> _held;

    public StockCredit(IEnumerable<(int WarehouseId, int ProductVariantId, int Quantity)> held) =>
        _held = held
            .GroupBy(x => (x.WarehouseId, x.ProductVariantId))
            .ToDictionary(x => x.Key, x => x.Sum(i => i.Quantity));

    public int AvailableFor(Stock stock) =>
        stock.Available + _held.GetValueOrDefault((stock.WarehouseID, stock.ProductVariantID));
}
