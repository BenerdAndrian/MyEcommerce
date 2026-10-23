using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Đóng gói của add-on (user duyệt 2026-10-23, thay D10 "add-on không có cân nặng"): add-on có thể không ảnh hưởng, CỘNG THÊM
// (thiệp, ruy băng: thêm cân nặng / kích thước) hoặc THAY THẾ quy cách (hộp quà premium: món hàng nằm trong hộp). Có thể ghi đè
// theo sản phẩm / variant + add-on (AddOnPackagingOverride). Không chọn add-on đóng gói → dùng PackagingSpec thường.
public enum AddOnPackagingEffect
{
    None = 0,
    // Cộng vào quy cách 1 đơn vị (theo dòng: chỉ cộng cân nặng, chia đều cho các đơn vị)
    Add = 1,
    // Thay kích thước 1 đơn vị bằng kích thước hộp; cân nặng = hàng + hộp. Chỉ tính theo đơn vị (mỗi cái một hộp)
    Replace = 2
}

// Quy cách 1 đơn vị đã đóng gói của một sản phẩm / variant khi có add-on này (đầy đủ, không phải phần cộng thêm).
// Đúng một trong ProductId / ProductVariantId; variant ưu tiên hơn sản phẩm.
public class AddOnPackagingOverride
{
    public int Id { get; set; }
    public int AddOnId { get; set; }
    public int? ProductId { get; set; }
    public int? ProductVariantId { get; set; }
    public decimal Weight { get; set; }
    public decimal Length { get; set; }
    public decimal Width { get; set; }
    public decimal Height { get; set; }
}

public class AddOnPackagingOverrideConfiguration : IEntityTypeConfiguration<AddOnPackagingOverride>
{
    public void Configure(EntityTypeBuilder<AddOnPackagingOverride> builder)
    {
        builder.ToTable("AddOnPackagingOverrides", t => t.HasCheckConstraint("CK_AddOnPackagingOverrides_Owner",
            "([ProductId] IS NOT NULL AND [ProductVariantId] IS NULL) OR ([ProductId] IS NULL AND [ProductVariantId] IS NOT NULL)"));
        foreach (var property in new[] { "Weight", "Length", "Width", "Height" })
            builder.Property<decimal>(property).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.AddOnId, x.ProductId }).IsUnique().HasFilter("[ProductId] IS NOT NULL");
        builder.HasIndex(x => new { x.AddOnId, x.ProductVariantId }).IsUnique().HasFilter("[ProductVariantId] IS NOT NULL");
        builder.HasOne<ProductAddOn>().WithMany().HasForeignKey(x => x.AddOnId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ef.Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.NoAction);
    }
}

// Luật thuần: kiểm định nghĩa + tính quy cách 1 đơn vị của dòng hàng khi có add-on đóng gói. Một chỗ cho báo giá checkout,
// đặt hàng, đổi địa chỉ, phân loại cồng kềnh và tính lại kiện khi đóng gói.
public static class AddOnPackagingRules
{
    // Add-on đóng gói đã chọn cho một dòng: thông số của add-on + bản ghi đè cho đúng sản phẩm / variant (nếu có)
    public sealed record Selected(
        int AddOnId, AddOnPackagingEffect Effect, AddOnPricingBasis PricingBasis,
        decimal Weight, decimal Length, decimal Width, decimal Height,
        AddOnPackagingOverride? Override,
        int? MaxUnitsPerParcel = null);

    public static string? ValidateDefinition(AddOnPackagingEffect effect, AddOnPricingBasis basis,
        decimal weight, decimal length, decimal width, decimal height, int? maxUnitsPerParcel = null)
    {
        if (!Enum.IsDefined(effect))
            return "Kiểu đóng gói của add-on không hợp lệ.";
        if (maxUnitsPerParcel != null && effect != AddOnPackagingEffect.Replace)
            return "Chỉ add-on thay quy cách đóng gói (hộp…) mới đặt số cái tối đa mỗi kiện.";
        if (maxUnitsPerParcel is < 1)
            return "Số cái tối đa mỗi kiện phải từ 1.";
        if (weight < 0 || length < 0 || width < 0 || height < 0)
            return "Cân nặng / kích thước đóng gói của add-on không được âm.";

        return effect switch
        {
            AddOnPackagingEffect.Replace when basis != AddOnPricingBasis.PerUnit =>
                "Add-on thay quy cách đóng gói (hộp quà…) phải tính theo từng đơn vị (mỗi cái một hộp).",
            AddOnPackagingEffect.Replace when length <= 0 || width <= 0 || height <= 0 =>
                "Add-on thay quy cách đóng gói cần kích thước hộp (dài, rộng, cao > 0).",
            AddOnPackagingEffect.Add when basis == AddOnPricingBasis.PerLine && (length > 0 || width > 0 || height > 0) =>
                "Add-on cộng thêm tính theo dòng chỉ cộng cân nặng, không cộng kích thước.",
            AddOnPackagingEffect.Add when weight == 0 && length == 0 && width == 0 && height == 0 =>
                "Add-on cộng thêm cần cân nặng hoặc kích thước cộng thêm.",
            _ => null
        };
    }

    // Một dòng chỉ thay quy cách được bằng một add-on (không thể vừa hộp A vừa hộp B)
    public static string? ValidateSelection(IEnumerable<AddOnPackagingEffect> effects) =>
        effects.Count(x => x == AddOnPackagingEffect.Replace) > 1
            ? "Mỗi dòng hàng chỉ chọn được một add-on thay quy cách đóng gói (hộp quà…)."
            : null;

    // Chia số lượng thành các kiện tối đa `maxPerParcel` cái, đầy trước (10, 4 → 4, 4, 2)
    public static List<int> ChunkQuantity(int quantity, int maxPerParcel)
    {
        var chunks = new List<int>();
        for (var left = quantity; left > 0; left -= maxPerParcel)
            chunks.Add(Math.Min(left, maxPerParcel));
        return chunks;
    }

    public static string? ValidateOverride(decimal weight, decimal length, decimal width, decimal height) =>
        weight <= 0 || length <= 0 || width <= 0 || height <= 0
            ? "Quy cách ghi đè cần cân nặng (gram) và kích thước (cm) lớn hơn 0."
            : null;

    // Quy cách 1 đơn vị của dòng `quantity` cái:
    //  1. Có add-on Thay thế → bản ghi đè của nó, không có thì (kích thước hộp, cân nặng hàng + hộp).
    //  2. Mỗi add-on Cộng thêm → cộng phần chênh: bản ghi đè − quy cách thường (nếu có ghi đè), không có thì thông số
    //     của add-on; tính theo dòng thì cân nặng chia đều cho các đơn vị, không cộng kích thước.
    // Không có add-on đóng gói → quy cách thường. Thiếu quy cách thường và không có ghi đè đầy đủ → null (thiếu spec).
    public static PackagingSpec? Resolve(PackagingSpec? normal, int quantity, IReadOnlyCollection<Selected> selected)
    {
        var relevant = selected.Where(x => x.Effect != AddOnPackagingEffect.None).ToList();
        if (relevant.Count == 0)
            return normal;

        var replace = relevant.FirstOrDefault(x => x.Effect == AddOnPackagingEffect.Replace);
        (decimal W, decimal L, decimal Wi, decimal H)? unit = replace == null
            ? normal == null ? null : (normal.Weight, normal.Length, normal.Width, normal.Height)
            : replace.Override is { } full
                ? (full.Weight, full.Length, full.Width, full.Height)
                : normal == null ? null : (normal.Weight + replace.Weight, replace.Length, replace.Width, replace.Height);

        if (unit == null)
            return null;

        var (weight, length, width, height) = unit.Value;
        foreach (var add in relevant.Where(x => x.Effect == AddOnPackagingEffect.Add))
        {
            if (add.Override is { } o && normal != null)
            {
                weight += Math.Max(0m, o.Weight - normal.Weight);
                length += Math.Max(0m, o.Length - normal.Length);
                width += Math.Max(0m, o.Width - normal.Width);
                height += Math.Max(0m, o.Height - normal.Height);
            }
            else if (add.PricingBasis == AddOnPricingBasis.PerLine)
            {
                weight += quantity > 0 ? add.Weight / quantity : add.Weight;
            }
            else
            {
                weight += add.Weight;
                length += add.Length;
                width += add.Width;
                height += add.Height;
            }
        }

        // Bản tính trong bộ nhớ (không lưu): giữ chủ / id của quy cách thường để truy vết
        return new PackagingSpec
        {
            MaxUnitsPerParcel = replace?.MaxUnitsPerParcel,
            Id = normal?.Id ?? 0,
            ProductId = normal?.ProductId,
            ProductVariantId = normal?.ProductVariantId,
            Quantity = 1,
            IsActive = true,
            Weight = weight,
            Length = length,
            Width = width,
            Height = height,
            Description = normal?.Description
        };
    }
}
