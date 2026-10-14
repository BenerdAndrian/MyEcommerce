using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class PromotionRewardConfiguration : IEntityTypeConfiguration<PromotionReward>
{
    public void Configure(EntityTypeBuilder<PromotionReward> builder)
    {
        builder.HasOne<ProductVariants>()
            .WithMany()
            .HasForeignKey(x => x.ProductVariantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
