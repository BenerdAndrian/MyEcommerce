public enum InventoryTransactionType
{
    Received,
    Adjust,
    Reserved,
    Released,
    Sale,
    Return,
    // s15v điều chuyển kho (thêm cuối: enum lưu dạng int)
    TransferOut,
    TransferIn,
    // s15v KS1: chuyển đổi tồn (hàng trơn → hàng đã khắc sẵn…)
    ConvertOut,
    ConvertIn,
    // s15v F&B 1c: hủy hàng / hao hụt (phiếu StockWriteOffs)
    WriteOff,
    // s15v F&B 2a: phiếu nấu mẻ (StockProductions) — xuất nguyên liệu / nhập bán thành phẩm (đảo phiếu dùng ngược lại)
    ProductionOut,
    ProductionIn,
    // s15v F&B 3b: phiếu kiểm kê đã duyệt — thiếu (hao hụt kiểm kê) / thừa (kiểm kê thừa)
    StocktakeOut,
    StocktakeIn
}