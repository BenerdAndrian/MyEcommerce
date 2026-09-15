using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

[Table("ProductSpecifications")]
//length,width,height,weight...
public class ProductAttribute : BaseEntity
{
    public int ProductId{set;get;}
    public virtual Product Product{set;get;} = null!;
    public int AttributeId{set;get;}
    public virtual Attribute Attribute{set;get;} = null!;
    public string? ValueString{set;get;} =null!;
    public decimal? ValueDecimal{set;get;} =null!;
    public bool? ValueBool{set;get;} =null!;
    public int? ValueInt{set;get;} =null!;
}