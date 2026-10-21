using System.ComponentModel.DataAnnotations;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// O2 (user duyệt design/category-option-templates.md 5.4 C): thư viện option dùng chung, độc lập với danh mục; danh mục
// chỉ giữ danh sách mẫu gợi ý (nhiều-nhiều). Sản phẩm SAO CHÉP mẫu thành ProductOptions / OptionValue của riêng nó và giữ
// liên kết truy vết (OptionTemplateId / OptionTemplateValueId) — sửa / xóa mẫu không đổi sản phẩm, đơn cũ.
public class OptionTemplate : Entity
{
    [Required, StringLength(50)]
    public string Name { get; set; } = null!;

    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<OptionTemplateValue> Values { get; set; } = [];
}

public class OptionTemplateValue : Entity
{
    public int OptionTemplateId { get; set; }
    public OptionTemplate OptionTemplate { get; set; } = null!;

    [Required, StringLength(100)]
    public string Value { get; set; } = null!;

    public int SortOrder { get; set; }
}

public class CategoryOptionTemplate : Entity
{
    public int CategoryId { get; set; }
    public int OptionTemplateId { get; set; }
    public OptionTemplate OptionTemplate { get; set; } = null!;
    public int SortOrder { get; set; }
}

public enum AttributeLevel
{
    Product = 0,
    Variant = 1
}

public class CategoryAttribute : Entity
{
    public int CategoryId { get; set; }
    public int AttributeId { get; set; }
    public Attribute Attribute { get; set; } = null!;
    public AttributeLevel Level { get; set; }
    // Bắt buộc khi tạo sản phẩm trong danh mục (cấp Product)
    public bool IsRequired { get; set; }
    public int SortOrder { get; set; }
}

public class OptionTemplateConfiguration : IEntityTypeConfiguration<OptionTemplate>
{
    public void Configure(EntityTypeBuilder<OptionTemplate> builder)
    {
        builder.ToTable("OptionTemplates");
        builder.HasIndex(x => x.Name).IsUnique();
    }
}

public class OptionTemplateValueConfiguration : IEntityTypeConfiguration<OptionTemplateValue>
{
    public void Configure(EntityTypeBuilder<OptionTemplateValue> builder)
    {
        builder.ToTable("OptionTemplateValues");
        builder.HasOne(x => x.OptionTemplate).WithMany(x => x.Values).HasForeignKey(x => x.OptionTemplateId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.OptionTemplateId, x.Value }).IsUnique();
    }
}

public class CategoryOptionTemplateConfiguration : IEntityTypeConfiguration<CategoryOptionTemplate>
{
    public void Configure(EntityTypeBuilder<CategoryOptionTemplate> builder)
    {
        builder.ToTable("CategoryOptionTemplates");
        builder.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.OptionTemplate).WithMany().HasForeignKey(x => x.OptionTemplateId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.CategoryId, x.OptionTemplateId }).IsUnique();
    }
}

public class CategoryAttributeConfiguration : IEntityTypeConfiguration<CategoryAttribute>
{
    public void Configure(EntityTypeBuilder<CategoryAttribute> builder)
    {
        builder.ToTable("CategoryAttributes");
        builder.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Attribute).WithMany().HasForeignKey(x => x.AttributeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.CategoryId, x.AttributeId }).IsUnique();
    }
}

// Liên kết truy vết sản phẩm → mẫu: không FK cascade (xóa mẫu do service gỡ liên kết trước)
public class ProductOptionTemplateLinkConfiguration : IEntityTypeConfiguration<ProductOptions>
{
    public void Configure(EntityTypeBuilder<ProductOptions> builder)
    {
        builder.HasOne<OptionTemplate>().WithMany().HasForeignKey(x => x.OptionTemplateId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class OptionValueTemplateLinkConfiguration : IEntityTypeConfiguration<OptionValue>
{
    public void Configure(EntityTypeBuilder<OptionValue> builder)
    {
        builder.HasOne<OptionTemplateValue>().WithMany().HasForeignKey(x => x.OptionTemplateValueId).OnDelete(DeleteBehavior.NoAction);
    }
}
