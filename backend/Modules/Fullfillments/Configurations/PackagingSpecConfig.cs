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

        builder.HasOne(x => x.ProductVariant)
            .WithMany()
            .HasForeignKey(x => x.ProductVariantId)
            .OnDelete(DeleteBehavior.Cascade);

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

        builder.HasIndex(x => x.ProductId)
            .IsUnique()
            .HasFilter("[ProductId] IS NOT NULL");

        builder.HasIndex(x => x.ProductVariantId)
            .IsUnique()
            .HasFilter("[ProductVariantId] IS NOT NULL");
    }
}