using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class ProductAttributeConfiguration
    : IEntityTypeConfiguration<ProductAttribute>
{
    public void Configure(
        EntityTypeBuilder<ProductAttribute> builder)
    {
        builder.ToTable("ProductSpecifications");

        builder.HasKey(x => x.Id);

        builder.HasOne(x => x.Product)
            .WithMany(x => x.ProductAttributes)
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Attribute)
            .WithMany()
            .HasForeignKey(x => x.AttributeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.ValueString)
            .HasMaxLength(500);

        builder.HasIndex(x => new
        {
            x.ProductId,
            x.AttributeId
        })
        .IsUnique();
    }
}