using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v F&B 1d (design/food-beverage.md FB8): tùy chọn chế biến — cách làm món (ít đá, 70 % đường, không hành), KHÁC biến thể (món khác
// hẳn: size) và add-on (phần thêm có tiền: topping, khắc tên). Không mã / tồn / giá riêng (giá chênh: chưa làm, topping có giá = add-on).
// Dùng chung mọi ngành, gắn vào sản phẩm; lựa chọn có thể chỉnh định lượng ± (chỉ áp cho món làm khi gọi).
public class ModifierGroup : BaseEntity
{
    public string Name { get; set; } = null!;
    // Mỗi phần chọn từ MinSelect tới MaxSelect lựa chọn của nhóm (MinSelect ≥ 1 = nhóm bắt buộc)
    public int MinSelect { get; set; }
    public int MaxSelect { get; set; } = 1;
    public bool IsActive { get; set; } = true;
    public List<ModifierOption> Options { get; set; } = [];
}

public class ModifierOption : Entity
{
    public int ModifierGroupId { get; set; }
    public string Name { get; set; } = null!;
    public int SortOrder { get; set; }
    // Phần không chọn gì ở nhóm này → dùng các lựa chọn mặc định (vd. "Đá bình thường")
    public bool IsDefault { get; set; }
    // Không xóa lựa chọn đã bán (đơn chụp lại): bỏ khỏi nhóm = tắt
    public bool IsActive { get; set; } = true;
    public List<ModifierOptionIngredient> Ingredients { get; set; } = [];
}

// ± lượng nguyên liệu cho MỘT phần (đơn vị gốc của nguyên liệu), vd. "Ít đá" −50 g đá
public class ModifierOptionIngredient : Entity
{
    public int ModifierOptionId { get; set; }
    public int IngredientVariantId { get; set; }
    public int QuantityDelta { get; set; }
}

public class ProductModifierGroup : Entity
{
    public int ProductId { get; set; }
    public int ModifierGroupId { get; set; }
    public int SortOrder { get; set; }
}

public class ModifierConfiguration : IEntityTypeConfiguration<ModifierGroup>, IEntityTypeConfiguration<ModifierOption>,
    IEntityTypeConfiguration<ModifierOptionIngredient>, IEntityTypeConfiguration<ProductModifierGroup>
{
    public void Configure(EntityTypeBuilder<ModifierGroup> builder)
    {
        builder.ToTable("ModifierGroups");
        builder.Property(x => x.Name).HasMaxLength(ModifierRules.MaxNameLength).IsRequired();
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        builder.HasIndex(x => x.Name).IsUnique();
        builder.HasMany(x => x.Options).WithOne().HasForeignKey(x => x.ModifierGroupId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ModifierOption> builder)
    {
        builder.ToTable("ModifierOptions");
        builder.Property(x => x.Name).HasMaxLength(ModifierRules.MaxNameLength).IsRequired();
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        builder.HasIndex(x => new { x.ModifierGroupId, x.Name }).IsUnique();
        builder.HasMany(x => x.Ingredients).WithOne().HasForeignKey(x => x.ModifierOptionId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ModifierOptionIngredient> builder)
    {
        builder.ToTable("ModifierOptionIngredients");
        builder.HasIndex(x => new { x.ModifierOptionId, x.IngredientVariantId }).IsUnique();
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.IngredientVariantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ProductModifierGroup> builder)
    {
        builder.ToTable("ProductModifierGroups");
        builder.HasIndex(x => new { x.ProductId, x.ModifierGroupId }).IsUnique();
        builder.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ModifierGroup>().WithMany().HasForeignKey(x => x.ModifierGroupId).OnDelete(DeleteBehavior.Restrict);
    }
}
