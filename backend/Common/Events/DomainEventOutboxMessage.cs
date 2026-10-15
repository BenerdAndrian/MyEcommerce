using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

[Table("DomainEventOutbox")]
public class DomainEventOutboxMessage
{
    public long Id { get; set; }

    public Guid EventId { get; set; }

    // Tên kiểu sự kiện (DomainEventTypeRegistry), payload JSON của record
    [MaxLength(200)]
    public string Type { get; set; } = null!;

    public string Payload { get; set; } = null!;

    public DateTime OccurredAt { get; set; }

    public DomainEventOutboxStatus Status { get; set; } = DomainEventOutboxStatus.Pending;

    public int Attempts { get; set; }

    public DateTime? NextAttemptAt { get; set; }

    public DateTime? LockedUntil { get; set; }

    [MaxLength(1000)]
    public string? LastError { get; set; }

    public DateTime? ProcessedAt { get; set; }
}

public enum DomainEventOutboxStatus
{
    Pending,
    Processing,
    Completed,
    Failed
}
