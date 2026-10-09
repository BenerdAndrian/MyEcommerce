
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

[Table("ImageDeletionJobs")]
public class ImageDeletionJob : Entity
{
    [Required]
    [MaxLength(255)]
    public string PublicId { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int RetryCount { get; set; } = 0;

    public ImageDeletionJobStatus Status { get; set; }
        = ImageDeletionJobStatus.Pending;

    public DateTime? NextRetryAt { get; set; }

    public DateTime? ProcessedAt { get; set; }

    [MaxLength(2000)]
    public string? LastError { get; set; }

    public DateTime? LockedUntil { get; set; }
}

public enum ImageDeletionJobStatus
{
    Pending = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3
}