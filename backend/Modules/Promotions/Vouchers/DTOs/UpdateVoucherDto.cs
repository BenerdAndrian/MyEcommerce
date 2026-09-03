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
}