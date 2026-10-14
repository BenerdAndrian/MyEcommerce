using System.ComponentModel.DataAnnotations.Schema;

[Table("AfterSalesExchangeItem")]
public class AfterSalesExchangeItem : Entity
{
    public int AfterSalesId { get; set; }

    public int ProductVariantId { get; set; }
    public virtual ProductVariants ProductVariant{set;get;}

    public int Quantity { get; set; }
    // Giá bán 1 đơn vị hàng đổi lúc khách tạo yêu cầu (tính chênh lệch, policy 22)
    [Microsoft.EntityFrameworkCore.Precision(18, 2)]
    public decimal? UnitPriceSnapshot { get; set; }

    public virtual AfterSales AfterSales { get; set; } = null!;
}