using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
//return
[Table("AfterSalesItem")]
public class AfterSalesItem : Entity
{
    public int AfterSalesId { get; set; }

    // Item khách mua và gửi trả
    public int OrderItemId { get; set; }

    public int ProductVariantId { get; set; }
    public virtual ProductVariants ProductVariants{set;get;}

    public int ReturnQuantity { get; set; }

    public virtual AfterSales AfterSales { get; set; } = null!;
}