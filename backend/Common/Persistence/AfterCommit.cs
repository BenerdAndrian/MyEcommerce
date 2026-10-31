using System.Data.Common;
using System.Runtime.CompilerServices;
using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

// Realtime RT5 (design/realtime.md): việc phụ (đẩy gợi ý màn hình…) chỉ chạy SAU KHI dữ liệu đã commit.
// Gọi từ đâu cũng được: không có transaction → chạy ngay; đang trong transaction → xếp hàng, chạy khi commit, bỏ khi rollback.
// ⚙️ Không làm hỏng nghiệp vụ: lỗi của việc phụ chỉ log.
public interface IAfterCommit
{
    Task RunAsync(Func<CancellationToken, Task> action, CancellationToken ct = default);
}

public sealed class AfterCommit(StoreDbContext db, AfterCommitInterceptor interceptor, ILogger<AfterCommit> logger) : IAfterCommit
{
    public async Task RunAsync(Func<CancellationToken, Task> action, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction != null)
        {
            interceptor.Enqueue(db, action);
            return;
        }
        await AfterCommitInterceptor.SafeRunAsync(action, logger, ct);
    }
}

// Singleton gắn vào DbContext (Program.cs / AppHarness): hàng đợi theo từng DbContext (bảng yếu, không giữ context sống)
public sealed class AfterCommitInterceptor(ILogger<AfterCommitInterceptor> logger) : DbTransactionInterceptor
{
    private readonly ConditionalWeakTable<DbContext, List<Func<CancellationToken, Task>>> _queues = new();

    public void Enqueue(DbContext context, Func<CancellationToken, Task> action)
    {
        var queue = _queues.GetOrCreateValue(context);
        lock (queue)
            queue.Add(action);
    }

    public override async Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        foreach (var action in Take(eventData.Context))
            await SafeRunAsync(action, logger, CancellationToken.None);
    }

    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        foreach (var action in Take(eventData.Context))
            SafeRunAsync(action, logger, CancellationToken.None).GetAwaiter().GetResult();
    }

    public override Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Take(eventData.Context);
        return Task.CompletedTask;
    }

    public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => Take(eventData.Context);

    // Transaction trước bị bỏ (dispose không commit / rollback không qua EF) → việc còn xếp hàng thuộc dữ liệu chưa lưu: bỏ khi transaction mới bắt đầu
    public override ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        Take(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
    {
        Take(eventData.Context);
        return result;
    }

    public override Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Take(eventData.Context);
        return Task.CompletedTask;
    }

    private List<Func<CancellationToken, Task>> Take(DbContext? context)
    {
        if (context == null || !_queues.TryGetValue(context, out var queue))
            return [];
        lock (queue)
        {
            var items = queue.ToList();
            queue.Clear();
            return items;
        }
    }

    internal static async Task SafeRunAsync(Func<CancellationToken, Task> action, ILogger logger, CancellationToken ct)
    {
        try
        {
            await action(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Việc sau commit (realtime…) lỗi, bỏ qua.");
        }
    }
}
