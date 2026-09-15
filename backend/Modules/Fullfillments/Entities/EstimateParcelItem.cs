using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

[Table("EstimateParcelItems")]
public class EstimateParcelItem : Entity
{

    public int ProductVariantId{set;get;}
    public ProductVariants ProductVariant{set;get;} =null!;
    public int Quantity{set;get;}
   
}