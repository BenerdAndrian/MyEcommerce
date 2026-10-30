// Nguồn của một lần tăng tồn (s15e P1). Unspecified = giao dịch trước khi có trường này / không phải nhập hàng.
public enum InventorySourceType
{
    Unspecified = 0,
    PurchaseOrder = 1,
    OpeningBalance = 2,
    Owned = 3,
    Gift = 4,
    Return = 5,
    Adjustment = 6,
    Other = 7,
    // s15v: hàng chuyển từ kho khác (phiếu điều chuyển)
    Transfer = 8,
    // s15v KS1: hàng tạo ra từ chuyển đổi tồn (phiếu StockConversions)
    Conversion = 9,
    // s15v F&B 1e-2: phiếu mua nhanh / đi chợ (QuickPurchases), không cần nhà cung cấp
    QuickPurchase = 10,
    // s15v F&B 2a: bán thành phẩm / thành phẩm từ phiếu nấu mẻ
    Production = 11
}
