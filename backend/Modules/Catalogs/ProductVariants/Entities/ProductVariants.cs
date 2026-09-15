using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

//Jeans1 - size - M
//Jeans1 - color - white

[Table("ProductVariants")]
public class ProductVariants : Entity
{
    [Required]
    public int ProductID { set; get; }

    [Required]
    [ForeignKey(nameof(ProductID))]
    public virtual Product Product { set; get; } = null!;

    [Required]
    [StringLength(100)]
    public String SKU{set;get;} = null!;
    
    [Precision(18,2)]
    public Decimal Price{set;get;}
    
    public int SoldQuantity {set;get;} = 0;
    
    //thuộc tính hỗ trợ đóng gói, ko cần expose thuộc tính này.
    public bool IsRequiredSeparateParcel { get; set; }
    public bool IsActive{set;get;}
    public virtual PackagingSpec PackagingSpec{set;get;} =null!;
    public virtual ICollection<ProductVariantValue> ProductVariantValues{set;get;} 
    = new List<ProductVariantValue>();
    public virtual ICollection<ProductImage> ProductImages{set;get;} = new List<ProductImage>();
    public virtual ICollection<Stock> Stock{set;get;}
    = new List<Stock>();
}