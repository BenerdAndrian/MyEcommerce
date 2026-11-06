using System.ComponentModel.DataAnnotations;

public class CreateVoucherDto
{
    [Required]
    public int PromotionId { get; set; }

    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string VoucherName { get; set; } = null!;

    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string VoucherCode { get; set; } = null!;

    [StringLength(500)]
    public string? Description { get; set; }

    [Required]
    public DateTime StartedAt { get; set; }

    public DateTime? EndedAt { get; set; }

    /// <summary>
    /// Dùng khi Promotion không có EndedAt.
    /// Ví dụ: voucher có hiệu lực 7 ngày kể từ lúc cấp.
    /// </summary>
    public TimeSpan? ValidTimeDays { get; set; }

    public bool IsActive { get; set; } = true;

    // Tổng số lượt dùng tối đa của voucher; 0 = không giới hạn
    [Range(0, int.MaxValue)]
    public int UsageLimit { get; set; }

    // Khách tự lưu voucher ở trang ưu đãi (mỗi người một lần); ClaimLimit = số lượt lưu tối đa, 0 = không giới hạn
    public bool IsClaimable { get; set; }

    [Range(0, int.MaxValue)]
    public int ClaimLimit { get; set; }
}