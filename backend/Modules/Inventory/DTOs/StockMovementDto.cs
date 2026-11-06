// Một dòng lịch sử tồn (InventoryTransaction) trên trang chi tiết tồn kho: loại, số lượng, lý do, chứng từ liên quan
public class StockMovementDto
{
    public const int MaxTake = 200;

    public int Id { get; set; }
    public InventoryTransactionType Type { get; set; }
    public int Quantity { get; set; }
    public string? Reason { get; set; }
    public int? OrderId { get; set; }
    public InventorySourceType SourceType { get; set; }
    public decimal? UnitCost { get; set; }
    public int? StockTransferId { get; set; }
    public int? StocktakeId { get; set; }
    public int? StockWriteOffId { get; set; }
    public DateTime CreatedAt { get; set; }
}
