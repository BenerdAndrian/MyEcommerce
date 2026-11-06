using System.ComponentModel.DataAnnotations;

public class UpdateVoucherDto
{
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

    public TimeSpan? ValidTimeDays { get; set; }

    public bool IsActive { get; set; }

    // Khách tự lưu ở trang ưu đãi; ClaimLimit = số lượt lưu tối đa (0 = không giới hạn, không nhỏ hơn số đã lưu)
    public bool IsClaimable { get; set; }

    [Range(0, int.MaxValue)]
    public int ClaimLimit { get; set; }
}