using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("InventoryTransaction")]
public class InventoryTransaction : Entity
{

    public int StockID { get; set; }

    [ForeignKey(nameof(StockID))]
    public virtual Stock Stock { get; set; } = null!;

    public InventoryTransactionType Type { get; set; }

    public List<InventoryQuantityType> QuantityType { get; set; } = new();

    public int Quantity { get; set; }

    [StringLength(255)]
    public string? Reason { get; set; }

    public int? OrderID { get; set; }

    // Nguồn hàng nhập (s15e P1, design/procurement.md 5b): PO, tồn đầu kỳ, hàng có sẵn, được tặng… ; 0 = dữ liệu cũ
    public InventorySourceType SourceType { get; set; }

    // Dòng phiếu nhập của PO (nguồn PurchaseOrder)
    public int? GoodsReceiptLineId { get; set; }

    // Giá vốn đơn vị của lần nhập / xuất này (P2): nhập = giá nhập (hoặc bình quân hiện tại nếu không có giá),
    // xuất bán = bình quân tại lúc xuất, nhập lại hàng trả = giá đã xuất của đơn đó. null = chưa có giá vốn.
    public decimal? UnitCost { get; set; }
    // s15v: phiếu điều chuyển của dòng TransferOut / TransferIn
    public int? StockTransferId { get; set; }
    // s15v KS1: phiếu chuyển đổi tồn của dòng ConvertOut / ConvertIn
    public int? StockConversionId { get; set; }
    // s15v F&B 1c: phiếu hủy / hao hụt của dòng WriteOff
    public int? StockWriteOffId { get; set; }
    // s15v F&B 1e-2: dòng phiếu mua nhanh (nguồn QuickPurchase)
    public int? QuickPurchaseLineId { get; set; }
    // s15v F&B 2a: phiếu nấu mẻ của dòng ProductionOut / ProductionIn
    public int? StockProductionId { get; set; }
    // s15v F&B 3b: phiếu kiểm kê của dòng StocktakeOut / StocktakeIn
    public int? StocktakeId { get; set; }

    public DateTime CreatedAt { get; set; }
}