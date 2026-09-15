using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class ProductVariantSpecificationConfiguration
    : IEntityTypeConfiguration<ProductVariantSpecification>
{
    public void Configure(
        EntityTypeBuilder<ProductVariantSpecification> builder)
    {
        builder.ToTable("ProductVariantSpecifications");

        builder.HasKey(x => x.Id);

        builder.HasOne(x => x.ProductVariant)
            .WithMany()
            .HasForeignKey(x => x.ProductVariantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Attribute)
            .WithMany()
            .HasForeignKey(x => x.AttributeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.ValueString)
            .HasMaxLength(500);

        builder.HasIndex(x => new
        {
            x.ProductVariantId,
            x.AttributeId
        })
        .IsUnique();
    }
}