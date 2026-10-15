using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

// Suy sự kiện từ thay đổi entity (vd. Order đổi trạng thái) ngay trước khi lưu và ghi vào outbox trong CÙNG lần
// SaveChanges: mọi đường thay đổi (service, webhook, worker) đều phát sự kiện mà không phải sửa từng chỗ.
// Chỉ dùng cho entity đã tồn tại (đã có Id); sự kiện "tạo mới" phát tường minh qua IDomainEventOutbox.
public interface IEntityChangeEventSource
{
    IEnumerable<DomainEvent> Collect(IEnumerable<EntityEntry> modifiedEntries);
}

public sealed class DomainEventOutboxInterceptor(IEnumerable<IEntityChangeEventSource> sources) : SaveChangesInterceptor
{
    private readonly IEntityChangeEventSource[] _sources = sources.ToArray();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        AddEvents(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        AddEvents(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void AddEvents(DbContext? context)
    {
        if (context == null || _sources.Length == 0)
            return;

        context.ChangeTracker.DetectChanges();
        var modified = context.ChangeTracker.Entries().Where(x => x.State == EntityState.Modified).ToList();
        if (modified.Count == 0)
            return;

        foreach (var domainEvent in _sources.SelectMany(s => s.Collect(modified)))
            context.Set<DomainEventOutboxMessage>().Add(DomainEventOutbox.ToMessage(domainEvent));
    }
}
