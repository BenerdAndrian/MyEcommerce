using ef;
using Microsoft.EntityFrameworkCore;

// Gửi các sự kiện đến hạn trong outbox tới mọi IDomainEventHandler<T> (at-least-once, retry có backoff).
// Mỗi sự kiện chạy trong scope DI riêng: lỗi của một sự kiện không làm bẩn DbContext của sự kiện khác.
public interface IDomainEventDispatcher
{
    // Trả về số sự kiện đã xử lý xong trong lượt này
    Task<int> DispatchDueAsync(int batchSize = 50, CancellationToken cancellationToken = default);
}

public sealed class DomainEventDispatcher(
    IServiceScopeFactory scopeFactory,
    ILogger<DomainEventDispatcher> logger,
    TimeProvider timeProvider) : IDomainEventDispatcher
{
    internal const int MaxAttempts = 8;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(2);

    public async Task<int> DispatchDueAsync(int batchSize = 50, CancellationToken cancellationToken = default)
    {
        var claimed = await ClaimDueAsync(batchSize, cancellationToken);
        var completed = 0;

        foreach (var messageId in claimed)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            if (await DispatchOneAsync(messageId, cancellationToken))
                completed++;
        }

        return completed;
    }

    private async Task<List<long>> ClaimDueAsync(int batchSize, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        var now = timeProvider.GetUtcNow().UtcDateTime;

        var due = await db.Set<DomainEventOutboxMessage>()
            .Where(x =>
                (x.Status == DomainEventOutboxStatus.Pending && (x.NextAttemptAt == null || x.NextAttemptAt <= now)) ||
                (x.Status == DomainEventOutboxStatus.Processing && x.LockedUntil != null && x.LockedUntil <= now))
            .OrderBy(x => x.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        foreach (var message in due)
        {
            message.Status = DomainEventOutboxStatus.Processing;
            message.LockedUntil = now.Add(LockDuration);
        }

        await db.SaveChangesAsync(cancellationToken);
        return due.Select(x => x.Id).ToList();
    }

    private async Task<bool> DispatchOneAsync(long messageId, CancellationToken cancellationToken)
    {
        string? error = null;

        await using (var handlerScope = scopeFactory.CreateAsyncScope())
        {
            try
            {
                var db = handlerScope.ServiceProvider.GetRequiredService<StoreDbContext>();
                var message = await db.Set<DomainEventOutboxMessage>().AsNoTracking().SingleAsync(x => x.Id == messageId, cancellationToken);
                var domainEvent = DomainEventTypeRegistry.Deserialize(message.Type, message.Payload);
                var handlerType = typeof(IDomainEventHandler<>).MakeGenericType(domainEvent.GetType());

                foreach (var handler in handlerScope.ServiceProvider.GetServices(handlerType))
                {
                    await (Task)handlerType.GetMethod(nameof(IDomainEventHandler<DomainEvent>.HandleAsync))!
                        .Invoke(handler, [domainEvent, cancellationToken])!;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                error = (ex as System.Reflection.TargetInvocationException)?.InnerException?.Message ?? ex.Message;
                logger.LogWarning(ex, "Domain event {MessageId} failed.", messageId);
            }
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var statusDb = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
        var row = await statusDb.Set<DomainEventOutboxMessage>().SingleAsync(x => x.Id == messageId, cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        row.LockedUntil = null;

        if (error == null)
        {
            row.Status = DomainEventOutboxStatus.Completed;
            row.ProcessedAt = now;
            row.LastError = null;
        }
        else
        {
            row.Attempts++;
            row.LastError = error.Length > 1000 ? error[..1000] : error;
            row.Status = row.Attempts >= MaxAttempts ? DomainEventOutboxStatus.Failed : DomainEventOutboxStatus.Pending;
            row.NextAttemptAt = row.Status == DomainEventOutboxStatus.Pending
                ? now.AddSeconds(Math.Min(3600, 10 * Math.Pow(2, row.Attempts - 1)))
                : null;
        }

        await statusDb.SaveChangesAsync(cancellationToken);
        return error == null;
    }
}

public sealed class DomainEventDispatcherWorker(IDomainEventDispatcher dispatcher, ILogger<DomainEventDispatcherWorker> logger, IConfiguration configuration)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, configuration.GetValue("DomainEvents:PollSeconds", 5)));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Còn việc thì xử lý tiếp ngay, hết thì chờ
                while (await dispatcher.DispatchDueAsync(cancellationToken: stoppingToken) > 0) { }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Domain event dispatcher failed.");
            }

            await Task.Delay(interval, stoppingToken);
        }
    }
}
