using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v E6 (design/einvoice.md §8 + §8.1, user duyệt E6a–E6e 2026-10-29): hồ sơ pháp lý phải được KIỂM CHỨNG, shop không tự nới.
// E6b kiểm tự động (thuần) · E6c kế toán (role Accountant, khác người khai) duyệt · E6d khóa sau duyệt (sửa = bản đề xuất chờ duyệt)
// · E6a chứng từ (thông báo chấp nhận của cơ quan thuế…) · E6e cảnh báo hộ kinh doanh chạm ngưỡng doanh thu 1 tỷ.
// ⚠️ Quy ước ký hiệu theo TT 78/2021 tổng hợp từ nguồn thứ cấp — kế toán đối chiếu văn bản gốc trước khi dùng thật.
public static partial class InvoiceSeriesRules
{
    public const string AccountantRole = "Accountant";

    // Ký hiệu 6 ký tự: C (có mã CQT) / K (không mã) · 2 số năm phát hành · loại (T, D, L, M, N, B, G, H; M = khởi tạo từ máy tính tiền)
    // · 2 chữ in hoa do người bán đặt. Lưu được dạng 7 ký tự có mẫu số đứng đầu (vd. 1C26TAA).
    [GeneratedRegex("^(?<template>[1-6])?(?<code>[CK])(?<year>\\d{2})(?<type>[TDLMNBGH])(?<own>[A-Z]{2})$")]
    private static partial Regex SeriesPattern();

    public static List<string> Problems(string? templateCode, string? series, InvoiceKind kind, TaxMethod taxMethod, string? sellerTaxCode,
        LegalEntityType entityType, bool forStore, DateTime now)
    {
        var problems = new List<string>();
        var template = templateCode?.Trim();
        // Mẫu số: 1 = hóa đơn GTGT (khấu trừ), 2 = hóa đơn bán hàng (trực tiếp)
        if (template != null && template != (taxMethod == TaxMethod.Deduction ? "1" : "2"))
            problems.Add(taxMethod == TaxMethod.Deduction
                ? "Phương pháp khấu trừ dùng mẫu số 1 (hóa đơn GTGT)."
                : "Phương pháp trực tiếp dùng mẫu số 2 (hóa đơn bán hàng).");
        if (series == null)
        {
            // Hồ sơ mặc định phải có ký hiệu đã đăng ký; hồ sơ cửa hàng bỏ trống = dùng ký hiệu mặc định (kiểm trên giá trị hiệu lực)
            if (!forStore)
                problems.Add("Chưa nhập ký hiệu hóa đơn đã đăng ký với cơ quan thuế.");
        }
        else if (SeriesPattern().Match(series.Trim().ToUpperInvariant()) is not { Success: true } match)
            problems.Add("Ký hiệu hóa đơn không đúng định dạng (vd. C26TAA hoặc 1C26TAA).");
        else
        {
            if (match.Groups["template"].Success && template != null && match.Groups["template"].Value != template)
                problems.Add("Số đầu ký hiệu không khớp mẫu số.");
            var isCashRegister = match.Groups["type"].Value == "M";
            if (kind == InvoiceKind.CashRegister && !isCashRegister)
                problems.Add("Hóa đơn khởi tạo từ máy tính tiền cần ký hiệu loại M (ký tự thứ 4, vd. C26MAA).");
            if (kind != InvoiceKind.CashRegister && isCashRegister)
                problems.Add("Ký hiệu loại M chỉ dùng cho hóa đơn khởi tạo từ máy tính tiền.");
            if (isCashRegister && match.Groups["code"].Value != "C")
                problems.Add("Hóa đơn máy tính tiền là hóa đơn có mã (ký tự đầu C).");
            if (match.Groups["year"].Value != (now.Year % 100).ToString("D2"))
                problems.Add($"Ký hiệu năm {match.Groups["year"].Value} không phải năm phát hành {now.Year}: đăng ký ký hiệu năm mới với cơ quan thuế.");
        }
        var taxCode = sellerTaxCode?.Replace(" ", "");
        if (!forStore && taxCode != null && !InvoiceBuyerRules.IsCompanyTaxCode(taxCode) &&
            !(entityType == LegalEntityType.HouseholdBusiness && InvoiceBuyerRules.IsPersonalTaxCode(taxCode)))
            problems.Add("Mã số thuế người bán không hợp lệ.");
        return problems;
    }
}

public enum InvoiceIssuerRevisionStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    // Có bản đề xuất mới hơn thay thế
    Superseded = 3
}

// E6d: hồ sơ đã duyệt bị khóa — mọi thay đổi là một bản đề xuất (nhật ký luôn), bản đang dùng giữ nguyên tới khi kế toán duyệt
public class InvoiceIssuerProfileRevision : Entity
{
    public int ProfileId { get; set; }
    public string ProposedJson { get; set; } = null!;
    // Lỗi kiểm tự động lúc đề xuất (tham khảo; duyệt kiểm lại)
    public string? Problems { get; set; }
    public InvoiceIssuerRevisionStatus Status { get; set; }
    public int ProposedByUserId { get; set; }
    public DateTime ProposedAt { get; set; }
    public int? DecidedByUserId { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
}

public enum InvoiceIssuerDocumentKind
{
    // Thông báo chấp nhận đăng ký / thay đổi sử dụng hóa đơn điện tử của cơ quan thuế (mẫu 01/TB-ĐKĐT)
    TaxAuthorityAcceptance = 0,
    // Giấy chứng nhận đăng ký doanh nghiệp / hộ kinh doanh
    BusinessRegistration = 1,
    Other = 2
}

// E6a: chứng từ chứng minh diện / ký hiệu, file trên kho riêng tư (không URL công khai)
public class InvoiceIssuerDocument : Entity
{
    public int ProfileId { get; set; }
    public InvoiceIssuerDocumentKind Kind { get; set; }
    public string FileName { get; set; } = null!;
    public string ContentType { get; set; } = null!;
    public long SizeBytes { get; set; }
    public string StoragePublicId { get; set; } = null!;
    public string StorageResourceType { get; set; } = null!;
    public string StorageDeliveryType { get; set; } = null!;
    public string? Note { get; set; }
    public int UploadedByUserId { get; set; }
    public DateTime UploadedAt { get; set; }
    public DateTime? RemovedAt { get; set; }
    public int? RemovedByUserId { get; set; }
}

public class InvoiceIssuerControlsConfiguration : IEntityTypeConfiguration<InvoiceIssuerProfileRevision>, IEntityTypeConfiguration<InvoiceIssuerDocument>
{
    public void Configure(EntityTypeBuilder<InvoiceIssuerProfileRevision> builder)
    {
        builder.ToTable("InvoiceIssuerProfileRevisions");
        builder.Property(x => x.Status).IsConcurrencyToken();
        builder.Property(x => x.Problems).HasMaxLength(2000);
        builder.Property(x => x.DecisionNote).HasMaxLength(500);
        builder.HasIndex(x => new { x.ProfileId, x.Status });
        builder.HasOne<InvoiceIssuerProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<InvoiceIssuerDocument> builder)
    {
        builder.ToTable("InvoiceIssuerDocuments");
        builder.Property(x => x.FileName).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(x => x.StoragePublicId).HasMaxLength(300).IsRequired();
        builder.Property(x => x.StorageResourceType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.StorageDeliveryType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.HasIndex(x => new { x.ProfileId, x.Kind });
        builder.HasOne<InvoiceIssuerProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Restrict);
    }
}

// E6e: hộ kinh doanh khai "dưới 1 tỷ / năm" — doanh thu năm tiến gần / vượt ngưỡng thì báo cập nhật diện (bắt buộc hóa đơn máy tính tiền)
public static class InvoiceRevenueThresholdRules
{
    public const decimal Threshold = 1_000_000_000m;

    // 0 = chưa tới mức cảnh báo, 1 = ≥ alertPercent %, 2 = ≥ 100 %
    public static int Level(decimal revenue, int alertPercent) =>
        revenue >= Threshold ? 2 : revenue >= Threshold * Math.Clamp(alertPercent, 1, 100) / 100m ? 1 : 0;

    public static bool Applies(InvoiceIssuerProfile profile) =>
        profile.EntityType == LegalEntityType.HouseholdBusiness && !profile.AnnualRevenueAtLeastOneBillion;

    // Báo khi lên mức mới trong năm (đầu năm đếm lại)
    public static bool ShouldAlert(int? alertedYear, int alertedLevel, int year, int level) =>
        level > 0 && (alertedYear != year || level > alertedLevel);
}
