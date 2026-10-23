using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Add-on (tùy chọn thêm, user duyệt 2026-10-23, design/product-addons.md): khắc tên, gói quà, thiệp, bảo hành mở rộng...
// Gắn với dòng hàng (một bộ add-on cho cả dòng — v1), không phải biến thể. Có thể tiêu hao vật tư có tồn kho (ruy băng,
// giấy gói: MaterialVariantId × MaterialQuantity mỗi lần tính phí). Định nghĩa theo sản phẩm hoặc theo danh mục.
public enum AddOnInputType
{
    // Chọn / bỏ chọn
    None = 0,
    // Khách nhập chữ (nội dung khắc...), tối đa MaxTextLength
    Text = 1,
    // Chọn một lựa chọn (mỗi lựa chọn có giá riêng)
    Choice = 2
}

public enum AddOnPricingBasis
{
    // Tính theo từng đơn vị hàng của dòng (khắc từng cái)
    PerUnit = 0,
    // Tính một lần cho cả dòng (một lần gói quà)
    PerLine = 1
}

public class ProductAddOn
{
    public int Id { get; set; }
    // Đúng một trong hai: add-on riêng của sản phẩm hoặc dùng chung cho cả danh mục
    public int? ProductId { get; set; }
    public int? CategoryId { get; set; }

    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    // Giá của loại None / Text (≥ 0, 0 = miễn phí); loại Choice lấy giá của lựa chọn
    public decimal Price { get; set; }
    public AddOnInputType InputType { get; set; }
    public int? MaxTextLength { get; set; }
    public AddOnPricingBasis PricingBasis { get; set; }

    // D7: false = không hoàn tiền phần add-on khi trả hàng (vd đã khắc)
    public bool IsRefundable { get; set; } = true;
    // D8: true = hàng cá nhân hóa, không nhận trả vì đổi ý
    public bool IsPersonalised { get; set; }

    // D13 (user 2026-10-23): vật tư có tồn kho tiêu hao mỗi lần tính phí (null = không tồn kho)
    public int? MaterialVariantId { get; set; }
    public int MaterialQuantity { get; set; } = 1;

    // s15r (user 2026-10-23, thay D10): ảnh hưởng tới quy cách đóng gói 1 đơn vị (AddOnPackagingRules); gram / cm.
    // Cộng thêm: phần cộng vào; Thay thế: kích thước hộp + cân nặng hộp (cộng cân nặng hàng)
    public AddOnPackagingEffect PackagingEffect { get; set; }
    public decimal PackagingWeight { get; set; }
    public decimal PackagingLength { get; set; }
    public decimal PackagingWidth { get; set; }
    public decimal PackagingHeight { get; set; }
    // s15r (user 2026-10-23): chỉ add-on Thay thế — tối đa bao nhiêu cái (đã đóng hộp) mỗi kiện; null = không giới hạn riêng
    public int? MaxUnitsPerParcel { get; set; }

    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public List<ProductAddOnChoice> Choices { get; set; } = [];
}

public class ProductAddOnChoice
{
    public int Id { get; set; }
    public int AddOnId { get; set; }
    public string Label { get; set; } = null!;
    public decimal Price { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

// Tắt một add-on dùng chung của danh mục cho riêng một sản phẩm (D2)
public class ProductAddOnExclusion
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int AddOnId { get; set; }
}

public class ProductAddOnConfiguration :
    IEntityTypeConfiguration<ProductAddOn>,
    IEntityTypeConfiguration<ProductAddOnChoice>,
    IEntityTypeConfiguration<ProductAddOnExclusion>
{
    public void Configure(EntityTypeBuilder<ProductAddOn> builder)
    {
        builder.ToTable("ProductAddOns", t => t.HasCheckConstraint("CK_ProductAddOns_Scope",
            "([ProductId] IS NOT NULL AND [CategoryId] IS NULL) OR ([ProductId] IS NULL AND [CategoryId] IS NOT NULL)"));
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.Price).HasPrecision(18, 2);
        builder.Property(x => x.PackagingWeight).HasPrecision(18, 2);
        builder.Property(x => x.PackagingLength).HasPrecision(18, 2);
        builder.Property(x => x.PackagingWidth).HasPrecision(18, 2);
        builder.Property(x => x.PackagingHeight).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.ProductId, x.SortOrder });
        builder.HasIndex(x => new { x.CategoryId, x.SortOrder });
        builder.HasOne<ef.Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<es.Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.MaterialVariantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Choices).WithOne().HasForeignKey(x => x.AddOnId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<ProductAddOnChoice> builder)
    {
        builder.ToTable("ProductAddOnChoices");
        builder.Property(x => x.Label).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Price).HasPrecision(18, 2);
    }

    public void Configure(EntityTypeBuilder<ProductAddOnExclusion> builder)
    {
        builder.ToTable("ProductAddOnExclusions");
        builder.HasIndex(x => new { x.ProductId, x.AddOnId }).IsUnique();
        builder.HasOne<ef.Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ProductAddOn>().WithMany().HasForeignKey(x => x.AddOnId).OnDelete(DeleteBehavior.Cascade);
    }
}
