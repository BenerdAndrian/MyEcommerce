using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Add-on phase 2 (s15r): lựa chọn add-on của khách trên dòng giỏ và bản chụp trên dòng đơn.
// v1 (user 2026-10-23): một bộ add-on cho cả dòng; một add-on chỉ chọn một lần trên một dòng.

// Lựa chọn trên dòng giỏ: chỉ lưu ý định (add-on, lựa chọn, chữ khách nhập); giá/tên đọc lại lúc checkout
public class CartItemAddOn
{
    public int Id { get; set; }
    public int CartItemId { get; set; }
    public int AddOnId { get; set; }
    public int? ChoiceId { get; set; }
    public string? Text { get; set; }
}

// Bản chụp lúc đặt (giá, tên, cờ hoàn tiền / cá nhân hóa, vật tư): Admin đổi add-on sau đó không đổi đơn cũ.
// AddOnId / ChoiceId chỉ để truy vết + chặn xóa add-on đã dùng (không FK: bản chụp tự đủ thông tin).
public class OrderItemAddOn
{
    public int Id { get; set; }
    public int OrderItemId { get; set; }
    public int AddOnId { get; set; }
    public int? ChoiceId { get; set; }
    public string Name { get; set; } = null!;
    public string? ChoiceLabel { get; set; }
    public string? Text { get; set; }
    public decimal UnitPrice { get; set; }
    public int ChargeQuantity { get; set; }
    // = UnitPrice × ChargeQuantity (giá đầy đủ, không khuyến mại — D5)
    public decimal Amount { get; set; }
    // Phần giảm bằng điểm thưởng phân bổ cho add-on (D6); tiền thực trả = Amount − LoyaltyDiscountAmount
    public decimal LoyaltyDiscountAmount { get; set; }
    public bool IsRefundable { get; set; }
    public bool IsPersonalised { get; set; }
    public int? MaterialVariantId { get; set; }
    // Tổng vật tư đã dùng cho dòng (đã nhân số lần tính phí)
    public int MaterialQuantity { get; set; }
}

public class AddOnSelectionConfiguration :
    IEntityTypeConfiguration<CartItemAddOn>,
    IEntityTypeConfiguration<OrderItemAddOn>,
    IEntityTypeConfiguration<OrderItem>
{
    // Dòng vật tư trỏ về dòng cha (cùng đơn); xóa đơn xóa cả hai trong một lệnh nên không cascade ở đây
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.HasOne(x => x.AddOnParent).WithMany().HasForeignKey(x => x.AddOnParentOrderItemId).OnDelete(DeleteBehavior.ClientSetNull);
    }

    public void Configure(EntityTypeBuilder<CartItemAddOn> builder)
    {
        builder.ToTable("CartItemAddOns");
        builder.Property(x => x.Text).HasMaxLength(ProductAddOnRules.MaxText);
        builder.HasIndex(x => new { x.CartItemId, x.AddOnId }).IsUnique();
        builder.HasOne<CartItem>().WithMany(x => x.AddOns).HasForeignKey(x => x.CartItemId).OnDelete(DeleteBehavior.Cascade);
        // Add-on đang nằm trong giỏ: không xóa được (ProductAddOnService chặn 409, Admin tắt thay vì xóa)
        builder.HasOne<ProductAddOn>().WithMany().HasForeignKey(x => x.AddOnId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductAddOnChoice>().WithMany().HasForeignKey(x => x.ChoiceId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<OrderItemAddOn> builder)
    {
        builder.ToTable("OrderItemAddOns");
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ChoiceLabel).HasMaxLength(100);
        builder.Property(x => x.Text).HasMaxLength(ProductAddOnRules.MaxText);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.LoyaltyDiscountAmount).HasPrecision(18, 2);
        builder.HasIndex(x => x.AddOnId);
        builder.HasOne<OrderItem>().WithMany(x => x.AddOns).HasForeignKey(x => x.OrderItemId).OnDelete(DeleteBehavior.Cascade);
    }
}
