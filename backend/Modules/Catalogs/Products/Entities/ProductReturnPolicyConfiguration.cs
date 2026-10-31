using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// 2026-11-01 (CM6): sản phẩm cũ mặc định vẫn nhận trả đổi ý (giá trị mặc định ở DB, không chỉ ở C#)
public class ProductReturnPolicyConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder) =>
        builder.Property(x => x.ChangeOfMindReturnable).HasDefaultValue(true);
}
