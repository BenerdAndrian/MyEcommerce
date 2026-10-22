using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

//Jeans1 - size - M
//Jeans1 - color - white

// SKU duy nhất toàn hệ thống (trước s12 chỉ kiểm ở service, sai tham số → trùng SKU lọt qua)
[Microsoft.EntityFrameworkCore.Index(nameof(SKU), IsUnique = true)]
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
    public string SKU{set;get;} = null!;
    
    // Mã vạch (P4): mã hãng EAN/UPC hoặc mã nội bộ; duy nhất, không trùng SKU của variant khác (BarcodeRules)
    [StringLength(BarcodeRules.MaxLength)]
    public string? Barcode { get; set; }

    [Precision(18,2)]
    public decimal Price{set;get;}
    
    public int SoldQuantity {set;get;} = 0;
    
    //thuộc tính hỗ trợ đóng gói, ko cần expose thuộc tính này.
    public bool IsRequiredSeparateParcel { get; set; }
    public bool IsActive{set;get;}
    // Không map EF: 1 variant có nhiều PackagingSpec (theo Quantity); repository gán spec đơn vị
    [NotMapped]
    public PackagingSpec? PackagingSpec{set;get;}
    public virtual ICollection<ProductVariantValue> ProductVariantValues{set;get;} 
    = new List<ProductVariantValue>();
    public virtual ICollection<ProductImage> ProductImages{set;get;} = new List<ProductImage>();
    public virtual ICollection<Stock> Stock{set;get;}
    = new List<Stock>();
}

public class ProductVariantsBarcodeConfiguration : IEntityTypeConfiguration<ProductVariants>
{
    // ⚙️ Unique có lọc: nhiều variant chưa có mã (NULL) không đụng nhau; 2 người gán cùng mã cùng lúc → 1 bên 409
    public void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<ProductVariants> builder) =>
        builder.HasIndex(x => x.Barcode).IsUnique().HasFilter("[Barcode] IS NOT NULL");
}
