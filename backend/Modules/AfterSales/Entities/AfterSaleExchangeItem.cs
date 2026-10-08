using System.ComponentModel.DataAnnotations.Schema;

[Table("AfterSalesExchangeItem")]
public class AfterSalesExchangeItem : Entity
{
    public int AfterSalesId { get; set; }

    public int ProductVariantId { get; set; }
    public virtual ProductVariants ProductVariant{set;get;}

    public int Quantity { get; set; }

    public virtual AfterSales AfterSales { get; set; } = null!;
}