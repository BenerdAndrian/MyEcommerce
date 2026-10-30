using ef;
using es;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v F&B 1e-2 / FB20 (design/food-beverage.md §7): khoản ứng = nghĩa vụ hoàn lại cho người bỏ tiền ngoài ra trả một phiếu mua nhanh.
// 1e-2 chỉ tạo khoản (Open); 1e-3 thêm sổ hoàn ứng (từng lần hoàn, dòng đảo, chuyển thành vốn góp) và báo cáo.
public enum ExpenseAdvanceStatus
{
    Open = 0,
    PartiallyReimbursed = 1,
    Reimbursed = 2,
    ConvertedToCapital = 3
}

public class ExpenseAdvance : Entity
{
    public int WarehouseId { get; set; }
    public int QuickPurchaseId { get; set; }
    // Một lần trả "tiền ứng" của phiếu = một khoản ứng
    public int QuickPurchasePaymentId { get; set; }
    // FB20a: nhân viên có tài khoản (tra / báo được) hoặc tên tự do (chỉ Admin ghi, vd. chủ shop)
    public int? AdvancerUserId { get; set; }
    public string? AdvancerName { get; set; }
    public string Currency { get; set; } = "VND";
    public decimal Amount { get; set; }
    public decimal ReimbursedAmount { get; set; }
    public ExpenseAdvanceStatus Status { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    // ⚙️ 1e-3: hoàn ứng đồng thời → bên sau 409, không hoàn quá số còn nợ
    [ConcurrencyCheck]
    public int Version { get; set; }
}

public class ExpenseAdvanceConfiguration : IEntityTypeConfiguration<ExpenseAdvance>
{
    public void Configure(EntityTypeBuilder<ExpenseAdvance> builder)
    {
        builder.ToTable("ExpenseAdvances");
        builder.Property(x => x.AdvancerName).HasMaxLength(QuickPurchaseRules.MaxAdvancerNameLength);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.ReimbursedAmount).HasPrecision(18, 2);
        builder.HasIndex(x => x.QuickPurchasePaymentId).IsUnique();
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => x.AdvancerUserId);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QuickPurchase>().WithMany().HasForeignKey(x => x.QuickPurchaseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QuickPurchasePayment>().WithMany().HasForeignKey(x => x.QuickPurchasePaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.AdvancerUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
