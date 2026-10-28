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
    TransferIn
}