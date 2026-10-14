using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class PackagingSpecConfiguration
    : IEntityTypeConfiguration<PackagingSpec>
{
    public void Configure(
        EntityTypeBuilder<PackagingSpec> builder)
    {
        builder.ToTable("PackagingSpecs", table =>
        {
            table.HasCheckConstraint(
                "CK_PackagingSpec_ProductOrVariant",
                """
                (ProductId IS NOT NULL AND ProductVariantId IS NULL)
                OR
                (ProductId IS NULL AND ProductVariantId IS NOT NULL)
                """);
        });

        builder.HasKey(x => x.Id);

        // ==========================================
        // RELATIONSHIPS
        // ==========================================

        builder.HasOne(x => x.Product)
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        // Product -> ProductVariant -> PackagingSpec đã là 1 đường cascade; thêm cascade trực tiếp
        // từ variant làm SQL Server báo multiple cascade paths (lỗi 1785, DB nháp)
        builder.HasOne(x => x.ProductVariant)
            .WithMany()
            .HasForeignKey(x => x.ProductVariantId)
            .OnDelete(DeleteBehavior.ClientCascade);

        // ==========================================
        // PROPERTIES
        // ==========================================

        builder.Property(x => x.Weight)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.Width)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.Length)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.Height)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.ImageUrl)
            .HasMaxLength(1000);

        builder.Property(x => x.PublicId)
            .HasMaxLength(255);

        builder.Property(x => x.Description)
            .HasMaxLength(1000);

        // ==========================================
        // UNIQUE
        // ==========================================

        // Mỗi product/variant có nhiều spec theo số lượng đóng gói (spec đơn vị = Quantity nhỏ nhất):
        // duy nhất theo (chủ, Quantity), không phải theo chủ
        builder.HasIndex(x => new { x.ProductId, x.Quantity })
            .IsUnique()
            .HasFilter("[ProductId] IS NOT NULL");

        builder.HasIndex(x => new { x.ProductVariantId, x.Quantity })
            .IsUnique()
            .HasFilter("[ProductVariantId] IS NOT NULL");
    }
}