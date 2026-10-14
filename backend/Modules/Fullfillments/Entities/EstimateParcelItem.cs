using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

[Table("EstimateParcelItems")]
public class EstimateParcelItem : Entity
{

     public int ProductId{set;get;}
    public virtual Product Product{set;get;}
    public int ProductVariantId{set;get;}
    public virtual ProductVariants ProductVariant{set;get;} = null!;
    public int Quantity{set;get;}

    // Cân nặng 1 đơn vị theo PackagingSpec (gram), chỉ dùng trong bộ nhớ để chia phí ship
    [NotMapped]
    public decimal UnitWeight{set;get;}
   
}