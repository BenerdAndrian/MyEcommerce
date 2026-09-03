public class VoucherDetailResponseDto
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

    public List<UserVoucherResponseDto> Users { get; set; } = [];
}