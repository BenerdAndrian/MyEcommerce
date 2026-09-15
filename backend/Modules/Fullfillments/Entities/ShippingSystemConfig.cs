using System.ComponentModel.DataAnnotations.Schema;

[Table("ShippingSystemConfigs")]
public class ShippingSystemConfig : Entity
{
    public decimal OversizedMaxWeight { get; set; }

    public decimal OversizedMaxLength { get; set; }

    public decimal OversizedMaxWidth { get; set; }

    public decimal OversizedMaxHeight { get; set; }

    public decimal OversizedMaxDimensionSum { get; set; }

    public DateTime UpdatedAt { get; set; }
}