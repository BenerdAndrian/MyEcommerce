using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

public class DomainEventOutboxMessageConfiguration : IEntityTypeConfiguration<DomainEventOutboxMessage>
{
    public void Configure(EntityTypeBuilder<DomainEventOutboxMessage> builder)
    {
        builder.HasIndex(x => x.EventId).IsUnique();
        builder.HasIndex(x => new { x.Status, x.NextAttemptAt });
    }
}

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        // Dispatcher gửi lại cùng sự kiện không tạo thông báo thứ hai
        builder.HasIndex(x => x.DedupKey).IsUnique().HasFilter("[DedupKey] IS NOT NULL");
    }
}
