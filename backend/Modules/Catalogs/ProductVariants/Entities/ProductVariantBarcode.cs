using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public enum VariantBarcodeSource
{
    Manufacturer = 0,
    Supplier = 1,
    Internal = 2,
    Other = 3
}

// Mã quét phụ của 1 variant (P4b): cùng hàng nhưng nhiều mã — 2 nhà cung cấp in mã khác nhau, hãng đổi mã khi đổi
// bao bì, tem nội bộ dán trước khi biết mã hãng. Mã chính vẫn là ProductVariants.Barcode.
public class ProductVariantBarcode : Entity
{
    public int ProductVariantId { get; set; }
    public ProductVariants ProductVariant { get; set; } = null!;

    [Required, StringLength(BarcodeRules.MaxLength)]
    public string Code { get; set; } = null!;

    public VariantBarcodeSource Source { get; set; }

    // Nhà cung cấp in mã này (Source = Supplier), tùy chọn
    public int? PartnerId { get; set; }

    [StringLength(300)]
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; }
}

public class ProductVariantBarcodeConfiguration : IEntityTypeConfiguration<ProductVariantBarcode>
{
    public void Configure(EntityTypeBuilder<ProductVariantBarcode> builder)
    {
        builder.ToTable("ProductVariantBarcodes");
        // ⚙️ Một mã phụ chỉ thuộc 1 variant (kiểm chéo với mã chính / SKU nằm ở VariantBarcodeService)
        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => x.ProductVariantId);
        builder.HasOne(x => x.ProductVariant).WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Partner>().WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
    }
}
