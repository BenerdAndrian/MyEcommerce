using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Cấu hình nghiệp vụ admin đổi được lúc chạy (không nằm trong appsettings, không cần deploy).
// Chỉ key có trong BusinessSettingDefinitions mới hợp lệ; chưa có dòng = giá trị mặc định đã chốt.
public class BusinessSetting : Entity
{
    public string Key { get; set; } = null!;
    public string Value { get; set; } = null!;
    public DateTime UpdatedAt { get; set; }
    public int? UpdatedByUserId { get; set; }
}

// Lịch sử thay đổi (append-only): ai đổi, lúc nào, từ giá trị nào sang giá trị nào, lý do
public class BusinessSettingChange : Entity
{
    public string Key { get; set; } = null!;
    public string? OldValue { get; set; }
    public string NewValue { get; set; } = null!;
    public DateTime ChangedAt { get; set; }
    public int? ChangedByUserId { get; set; }
    public string? Reason { get; set; }
}

public class BusinessSettingConfiguration :
    IEntityTypeConfiguration<BusinessSetting>,
    IEntityTypeConfiguration<BusinessSettingChange>
{
    public void Configure(EntityTypeBuilder<BusinessSetting> builder)
    {
        builder.ToTable("BusinessSettings");
        builder.Property(x => x.Key).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(500).IsRequired();
        builder.HasIndex(x => x.Key).IsUnique();
    }

    public void Configure(EntityTypeBuilder<BusinessSettingChange> builder)
    {
        builder.ToTable("BusinessSettingChanges");
        builder.Property(x => x.Key).HasMaxLength(100).IsRequired();
        builder.Property(x => x.OldValue).HasMaxLength(500);
        builder.Property(x => x.NewValue).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => new { x.Key, x.ChangedAt });
    }
}

public sealed record BusinessSettingDefinition(
    string Key,
    int DefaultValue,
    int MinValue,
    int MaxValue,
    string Unit,
    string Description);

// Danh mục key hợp lệ. Mặc định = giá trị người dùng đã chốt (2026-10-14); admin đổi qua API.
public static class BusinessSettingKeys
{
    // Đơn thanh toán online hết hạn nếu chưa thanh toán thành công (chỉ áp cho đơn tạo sau khi đổi)
    public const string UnpaidOnlineOrderTimeoutMinutes = "Orders.UnpaidOnlineTimeoutMinutes";

    // Hạn mở yêu cầu trả/đổi tính từ lúc giao thành công (snapshot vào item lúc giao)
    public const string AfterSalesRequestWindowDays = "AfterSales.RequestWindowDays";

    // Hạn khách bàn giao hàng trả cho carrier sau khi yêu cầu được duyệt (snapshot vào request)
    public const string AfterSalesReturnHandoverDays = "AfterSales.ReturnHandoverDays";

    // Tích điểm hạng (s15e): số tiền hàng đã trả (không gồm phí ship, tiền tệ của shop) cho 1 điểm
    public const string LoyaltyMoneyPerPoint = "Loyalty.MoneyPerPoint";

    // P4: 1 = phải quét đủ mã mọi đơn vị trong kiện mới xác nhận đóng gói được; 0 = quét là tùy chọn (mặc định)
    public const string PackingRequireScanBeforeConfirm = "Packing.RequireScanBeforeConfirm";

    // P6: thuế suất VAT (%) tách từ giá bán đã gồm thuế khi lập hóa đơn (snapshot trên hóa đơn) — CHỜ kế toán xác nhận
    public const string InvoiceVatRatePercent = "Invoices.VatRatePercent";

    // s15q: nhắc khách trước khi hết kỳ hạng thành viên N ngày (khi sẽ xuống / mất hạng); 0 = không nhắc
    public const string LoyaltyRankExpiryReminderDays = "Loyalty.RankExpiryReminderDays";

    // s15q: điểm tiêu được hết hạn sau N tháng kể từ lúc cộng (snapshot trên lô điểm); 0 = không hết hạn
    public const string LoyaltyPointLifetimeMonths = "Loyalty.PointLifetimeMonths";

    public static readonly IReadOnlyDictionary<string, BusinessSettingDefinition> All =
        new[]
        {
            new BusinessSettingDefinition(UnpaidOnlineOrderTimeoutMinutes, 60, 5, 7 * 24 * 60, "minutes",
                "Thời hạn thanh toán online trước khi đơn bị hủy tự động"),
            new BusinessSettingDefinition(AfterSalesRequestWindowDays, 15, 1, 90, "days",
                "Thời hạn mở yêu cầu trả/đổi sau khi giao thành công"),
            new BusinessSettingDefinition(AfterSalesReturnHandoverDays, 6, 1, 30, "days",
                "Thời hạn bàn giao hàng trả cho đơn vị vận chuyển sau khi yêu cầu được duyệt"),
            new BusinessSettingDefinition(LoyaltyMoneyPerPoint, 10_000, 1, 100_000_000, "currency",
                "Số tiền hàng khách đã trả (không gồm phí ship) để được 1 điểm hạng thành viên"),
            new BusinessSettingDefinition(LoyaltyPointLifetimeMonths, 12, 0, 120, "months",
                "Thời hạn điểm thưởng (tháng, tính từ lúc cộng; áp cho điểm cộng sau khi đổi); 0 = không hết hạn"),
            new BusinessSettingDefinition(LoyaltyRankExpiryReminderDays, 7, 0, 60, "days",
                "Nhắc khách trước khi hết kỳ hạng thành viên (khi sẽ xuống / mất hạng); 0 = không nhắc"),
            new BusinessSettingDefinition(InvoiceVatRatePercent, 10, 0, 20, "percent",
                "Thuế suất VAT áp khi lập hóa đơn điện tử (giá bán đã gồm thuế); cần kế toán xác nhận"),
            new BusinessSettingDefinition(PackingRequireScanBeforeConfirm, 0, 0, 1, "flag",
                "1 = kho phải quét mã đủ mọi sản phẩm trong kiện trước khi xác nhận đóng gói"),
        }.ToDictionary(x => x.Key, StringComparer.Ordinal);
}
