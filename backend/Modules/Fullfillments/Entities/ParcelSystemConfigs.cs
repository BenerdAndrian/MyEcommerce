using System.ComponentModel.DataAnnotations.Schema;

[Table("ParcelSystemConfigs")]
public class ParcelSystemConfig : Entity
{
    public decimal MaxParcelWeight { get; set; }

    public decimal MaxParcelLength { get; set; }

    public decimal MaxParcelWidth { get; set; }

    public decimal MaxParcelHeight { get; set; }

    public decimal MaxParcelDimensionSum { get; set; }

    public DateTime UpdatedAt { get; set; }
}