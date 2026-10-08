using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

[Table("EstimateParcelItems")]
public class EstimateParcelItem : Entity
{

     public int ProductId{set;get;}
    public virtual Product Product{set;get;}
    public int ProductVariantId{set;get;}
    public virtual ProductVariant ProductVariant{set;get;}
    public int Quantity{set;get;}
   
}