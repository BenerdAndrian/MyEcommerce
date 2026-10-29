using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15k (user duyệt 2026-10-22, design/reason-catalog.md phần B): mẫu lý do gợi ý cho các ô nhân viên phải ghi lý do.
// Màn hình cho chọn mẫu hoặc tự gõ; bản ghi nghiệp vụ lưu CHỮ (snapshot), không lưu id mẫu → sửa / xóa mẫu không
// đổi lịch sử. Mẫu báo cáo của khách nằm ở bảng riêng (ReportReasonTemplates, có FK từ báo cáo).

// Nơi dùng lý do. Lưu dạng số: chỉ thêm vào cuối.
public enum ReasonPurpose
{
    CancelRequestReject = 1,   // Admin từ chối yêu cầu hủy đơn (khách thấy)
    AfterSaleReject = 2,       // Admin từ chối yêu cầu đổi / trả (khách thấy)
    AccountLock = 3,           // Admin khóa tài khoản (chủ tài khoản thấy khi đăng nhập)
    InvoiceCancel = 4,         // Kế toán hủy hóa đơn điện tử
    InventoryAdjust = 5,       // Điều chỉnh tồn kho
    ReceiptLineReject = 6,     // Kho từ chối nhận một phần hàng của PO
    LoyaltyAdjust = 7,         // s15q: Admin điều chỉnh điểm thành viên (khách thấy)
    AddOnRefund = 8,           // s15t: Admin hoàn phí add-on khi đổi / trả (ghi trên nghĩa vụ hoàn)
    AccountDeletion = 9,       // s15u: khách chọn lý do khi yêu cầu xóa tài khoản (mẫu khách thấy, không bắt buộc)
    PosManualDiscount = 10,    // C3: lý do giảm giá tay tại quầy (bắt buộc, ghi trên đơn POS)
    // s15v F&B 1c (FB12–FB14): nhóm lý do do khách / do quán quyết định luật hủy món; hủy hàng hư / hết hạn; làm lại món
    StockWriteOff = 11,        // phiếu hủy hàng / nguyên liệu (hết hạn, hư hỏng…)
    DishCancelByCustomer = 12, // hủy món do khách (đổi ý, chờ lâu) — món đã làm thì không hủy được
    DishCancelByShop = 13,     // hủy món do quán (order sai, nghe nhầm, bếp làm sai) — món đã làm: hủy + ghi hao hụt
    DishRemake = 14            // làm lại món (khách phàn nàn chất lượng)
}

// Độ dài tối đa chữ lý do của từng nơi dùng (= cột / DTO của bản ghi nghiệp vụ)
public static class ReasonPurposes
{
    public static int MaxLength(ReasonPurpose purpose) => purpose switch
    {
        ReasonPurpose.InventoryAdjust => 100,
        ReasonPurpose.ReceiptLineReject => 300,
        ReasonPurpose.AddOnRefund => 400,      // PaymentRefund.Note (500) còn chỗ cho ghi chú giới hạn tiền của payment
        _ => 500
    };

    public static string Label(ReasonPurpose purpose) => purpose switch
    {
        ReasonPurpose.CancelRequestReject => "Từ chối yêu cầu hủy đơn",
        ReasonPurpose.AfterSaleReject => "Từ chối yêu cầu đổi / trả",
        ReasonPurpose.AccountLock => "Khóa tài khoản",
        ReasonPurpose.InvoiceCancel => "Hủy hóa đơn điện tử",
        ReasonPurpose.InventoryAdjust => "Điều chỉnh tồn kho",
        ReasonPurpose.ReceiptLineReject => "Từ chối nhận hàng",
        ReasonPurpose.LoyaltyAdjust => "Điều chỉnh điểm thành viên",
        ReasonPurpose.AddOnRefund => "Hoàn phí add-on",
        ReasonPurpose.AccountDeletion => "Yêu cầu xóa tài khoản",
        ReasonPurpose.PosManualDiscount => "Giảm giá tay tại quầy",
        ReasonPurpose.StockWriteOff => "Hủy hàng / hao hụt",
        ReasonPurpose.DishCancelByCustomer => "Hủy món do khách",
        ReasonPurpose.DishCancelByShop => "Hủy món do quán",
        ReasonPurpose.DishRemake => "Làm lại món",
        _ => purpose.ToString()
    };

    public static bool IsDefined(ReasonPurpose purpose) => Enum.IsDefined(purpose);
}

[Table("ReasonTemplates")]
public class ReasonTemplate : Entity
{
    public ReasonPurpose Purpose { get; set; }
    public string Title { get; set; } = null!;
    public string Text { get; set; } = null!;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class ReasonTemplateConfiguration : IEntityTypeConfiguration<ReasonTemplate>
{
    public void Configure(EntityTypeBuilder<ReasonTemplate> builder)
    {
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Text).HasMaxLength(500).IsRequired();
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        // Tiêu đề không trùng trong một nơi dùng; danh sách theo nơi dùng, đang bật, thứ tự
        builder.HasIndex(x => new { x.Purpose, x.Title }).IsUnique();
        builder.HasIndex(x => new { x.Purpose, x.IsActive, x.SortOrder });
    }
}

// Lý do gửi lên: chọn mẫu (TemplateId) và/hoặc tự gõ (Text). Chuỗi chuyển ngầm thành lý do tự gõ để code / test cũ
// gọi service bằng string vẫn chạy.
public sealed record ReasonInput(int? TemplateId, string? Text)
{
    public static implicit operator ReasonInput(string? text) => new(null, text);
}

// Luật thuần: chữ tự gõ (đã sửa từ mẫu hoặc gõ mới) được ưu tiên; không có thì dùng nguyên chữ của mẫu
public static class ReasonTextRules
{
    public static string? Choose(string? typedText, string? templateText)
    {
        var typed = typedText?.Trim();
        return string.IsNullOrEmpty(typed) ? templateText?.Trim() : typed;
    }
}

public class ReasonTemplateDto
{
    public int ReasonTemplateId { get; set; }
    public ReasonPurpose Purpose { get; set; }
    public string PurposeLabel { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string Text { get; set; } = null!;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; }
}

public class SaveReasonTemplateDto
{
    public ReasonPurpose Purpose { get; set; }

    [Required, StringLength(200)]
    public string Title { get; set; } = null!;

    [Required, StringLength(500)]
    public string Text { get; set; } = null!;

    [Range(0, 10_000)]
    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

// Body chung cho thao tác cần lý do: chọn mẫu (reasonTemplateId) và/hoặc tự nhập (reason, ưu tiên khi có)
public class ReasonRequestDto
{
    public int? ReasonTemplateId { get; set; }

    [StringLength(500)]
    public string? Reason { get; set; }

    public ReasonInput ToInput() => new(ReasonTemplateId, Reason);
}
