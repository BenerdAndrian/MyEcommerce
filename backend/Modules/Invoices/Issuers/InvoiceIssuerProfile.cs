using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// I2 (design/einvoice.md, user duyệt 2026-10-27): hồ sơ phát hành hóa đơn — một hồ sơ mặc định của shop (StoreId null,
// dùng cho đơn online) + cửa hàng ghi đè (E3). Mọi ngành dùng chung; khác nhau chỉ ở cấu hình + diện pháp lý.

// Loại hóa đơn
public enum InvoiceKind
{
    Standard = 0,
    // Hóa đơn điện tử khởi tạo từ máy tính tiền
    CashRegister = 1
}

// E2: lập lúc nào (được phép hay không do InvoiceRegimeRules quyết theo diện pháp lý)
public enum IssueTiming
{
    // Khi giao hàng thành công (chuyển quyền sở hữu với đơn giao)
    OnDelivery = 0,
    // Ngay khi bán tại quầy (khách nhận hàng tại chỗ)
    AtSale = 1,
    // Chỉ khi khách yêu cầu
    OnCustomerRequest = 2,
    // Gộp cuối ngày
    EndOfDayBatch = 3
}

public enum LegalEntityType
{
    Enterprise = 0,
    HouseholdBusiness = 1
}

public enum TaxMethod
{
    // Khấu trừ (VAT)
    Deduction = 0,
    // Trực tiếp / theo tỷ lệ trên doanh thu
    Direct = 1
}

public class InvoiceIssuerProfile : BaseEntity
{
    // null = hồ sơ mặc định của shop; có giá trị = ghi đè cho một cửa hàng (POS)
    public int? StoreId { get; set; }

    // Người bán (in trên hóa đơn); hồ sơ cửa hàng bỏ trống = lấy của hồ sơ mặc định
    public string? SellerName { get; set; }
    public string? SellerTaxCode { get; set; }
    public string? SellerAddress { get; set; }

    // Mã adapter nhà cung cấp (IEInvoiceProvider.Code); null = EInvoice:Provider
    public string? ProviderCode { get; set; }
    // Mẫu số / ký hiệu đăng ký với cơ quan thuế (theo nhà cung cấp)
    public string? TemplateCode { get; set; }
    public string? Series { get; set; }

    public InvoiceKind Kind { get; set; }
    public IssueTiming Timing { get; set; }

    // Diện pháp lý (E2): quyết định loại hóa đơn bắt buộc và cách lập được phép
    public LegalEntityType EntityType { get; set; }
    public bool SellsDirectlyToConsumers { get; set; }
    // Hộ kinh doanh doanh thu từ 1 tỷ / năm
    public bool AnnualRevenueAtLeastOneBillion { get; set; }
    public TaxMethod TaxMethod { get; set; }
    // Kế toán của shop xác nhận diện pháp lý (bắt buộc trước khi phát hành qua nhà cung cấp thật)
    public DateTime? RegimeConfirmedAt { get; set; }
    public int? RegimeConfirmedByUserId { get; set; }
    // Phiên bản bảng luật đã kiểm hồ sơ (InvoiceRegimeRules)
    public string RegimeRuleVersion { get; set; } = "";
    // s15v E6c: người khai / sửa gần nhất (người duyệt phải khác người này)
    public int? UpdatedByUserId { get; set; }
    // s15v E6e: đã báo chạm ngưỡng doanh thu năm nào, mức nào (1 = ≥ % cảnh báo, 2 = ≥ 1 tỷ)
    public int? RevenueAlertYear { get; set; }
    public int RevenueAlertLevel { get; set; }
}

public class InvoiceIssuerProfileConfiguration : IEntityTypeConfiguration<InvoiceIssuerProfile>
{
    public void Configure(EntityTypeBuilder<InvoiceIssuerProfile> builder)
    {
        builder.ToTable("InvoiceIssuerProfiles");
        builder.Property(x => x.SellerName).HasMaxLength(200);
        builder.Property(x => x.SellerTaxCode).HasMaxLength(20);
        builder.Property(x => x.SellerAddress).HasMaxLength(500);
        builder.Property(x => x.ProviderCode).HasMaxLength(30);
        builder.Property(x => x.TemplateCode).HasMaxLength(20);
        builder.Property(x => x.Series).HasMaxLength(20);
        builder.Property(x => x.RegimeRuleVersion).HasMaxLength(20);
        // Một hồ sơ mặc định + tối đa một hồ sơ cho mỗi cửa hàng
        builder.HasIndex(x => x.StoreId, "IX_InvoiceIssuerProfiles_StoreId").IsUnique().HasFilter("[StoreId] IS NOT NULL");
        builder.HasIndex(x => x.StoreId, "IX_InvoiceIssuerProfiles_Default").IsUnique().HasFilter("[StoreId] IS NULL");
    }
}
