using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("InventoryTransaction")]
public class InventoryTransaction
{
    [Key]
    public int InventoryTransactionID { get; set; }

    public int StockID { get; set; }

    [ForeignKey(nameof(StockID))]
    public Stock Stock { get; set; } = null!;

    public InventoryTransactionType Type { get; set; }

    public InventoryQuantityType QuantityType { get; set; }

    public int Quantity { get; set; }

    [StringLength(255)]
    public string? Reason { get; set; }

    public int? OrderID { get; set; }

    public DateTime CreatedAt { get; set; }
}