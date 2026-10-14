using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

[Table("Brands")]
public class Brand : BaseEntity
{
    public string BrandName{set;get;} =null!;
    public string? Description{set;get;}
    // Tùy chọn (DTO, validator, config đều không bắt buộc); trước đây NOT NULL → tạo brand không logo = 500
    public string? LogoUrl{set;get;}
    public string? WebsiteUrl{set;get;}
    public bool IsActive{set;get;}
    public ICollection<Product> Products { get; set; }
        = new List<Product>();
    // public ICollection<ProductOptions> ProductOptions{set;get;} = new List<ProductOptions>();
}