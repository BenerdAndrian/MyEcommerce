public class VoucherResponseDto
{
    public int PromotionVoucherId { get; set; }

    public int PromotionId { get; set; }

    public string VoucherName { get; set; } = null!;

    public string VoucherCode { get; set; } = null!;

    public string? Description { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? EndedAt { get; set; }

    public TimeSpan? ValidTimeDays { get; set; }

    public DateTime CreatedAt { get; set; }

    public bool IsActive { get; set; }

    public int UsedCount { get; set; }

    public int AssignedCount { get; set; }

    public int UsageLimit { get; set; }

    // Khách tự lưu: bật / số lượt lưu tối đa (0 = không giới hạn) / đã lưu
    public bool IsClaimable { get; set; }
    public int ClaimLimit { get; set; }
    public int ClaimedCount { get; set; }
}