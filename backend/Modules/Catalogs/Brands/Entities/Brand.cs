using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

[Table("Brands")]
public class Brand : BaseEntity
{
    public string BrandName{set;get;} =null!;
    public string? Description{set;get;}
    public string LogoUrl{set;get;} =null!;
    public string WebsiteUrl{set;get;} =null!;
    public bool IsActive{set;get;}
    public ICollection<Product> Products { get; set; }
        = new List<Product>();
    // public ICollection<ProductOptions> ProductOptions{set;get;} = new List<ProductOptions>();
}