using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

//Jeans1 - size - M
//Jeans1 - color - white

[Table("ProductVariantSpecifications")]
//length,width,height,weight...
public class ProductVariantSpecification : BaseEntity
{
    public int ProductVariantId{set;get;}
    public virtual ProductVariants ProductVariant{set;get;} =null!;
    public int AttributeId{set;get;}
    public virtual Attribute Attribute{set;get;} = null!;
    public string? ValueString{set;get;} =null!;
    public decimal? ValueDecimal{set;get;} =null!;
    public bool? ValueBool{set;get;} =null!;
    public int? ValueInt{set;get;} =null!;
}