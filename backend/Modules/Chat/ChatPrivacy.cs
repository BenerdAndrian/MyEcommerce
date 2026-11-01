using ef;
using Microsoft.EntityFrameworkCore;

public sealed class ChatPrivacy(StoreDbContext db, IPrivateDocumentStorage storage, IBusinessSettingsService settings,
    TimeProvider time, ILogger<ChatPrivacy> logger) : IAccountDataAnonymizer
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task AnonymizeAsync(int userId, CancellationToken ct)
    {
        var own = db.Set<ChatConversation>().Where(x => x.CustomerUserId == userId).Select(x => x.Id);
        await EraseAsync(db.Set<ChatMessage>().Where(x => own.Contains(x.ConversationId)), ct);
        // A closed staff account loses its identity, not the brand's replies: other customers keep their history.
        await db.Set<ChatMessage>().Where(x => x.SenderUserId == userId && !own.Contains(x.ConversationId))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SenderUserId, (int?)null), ct);
        await db.Set<ChatParticipant>().Where(x => own.Contains(x.ConversationId) || x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<ChatConversation>().Where(x => x.CustomerUserId == userId).ExecuteUpdateAsync(s =>
            s.SetProperty(x => x.CustomerUserId, (int?)null).SetProperty(x => x.AssignedUserId, (int?)null)
                .SetProperty(x => x.BlockReason, (string?)null).SetProperty(x => x.Status, ChatStatus.Closed)
                .SetProperty(x => x.Version, x => x.Version + 1), ct);
        await db.Set<ChatConversation>().Where(x => x.AssignedUserId == userId).ExecuteUpdateAsync(s =>
            s.SetProperty(x => x.AssignedUserId, (int?)null).SetProperty(x => x.Status, x => x.Status == ChatStatus.Open ? ChatStatus.Pending : x.Status)
                .SetProperty(x => x.Version, x => x.Version + 1), ct);
        await db.Set<ChatGrant>().Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<ChatRateCounter>().Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
    }

    private async Task<int> EraseAsync(IQueryable<ChatMessage> messages, CancellationToken ct)
    {
        var ids = messages.Select(x => x.Id);
        await db.Set<ChatAttachment>().Where(x => x.MessageId != null && ids.Contains(x.MessageId.Value) && x.DeletedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.DeletePending, true), ct);
        return await messages.Where(x => x.ErasedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.Text, "")
            .SetProperty(x => x.SenderUserId, (int?)null).SetProperty(x => x.ContextKind, (ChatContextKind?)null)
            .SetProperty(x => x.ContextId, (int?)null).SetProperty(x => x.RequestHash, "").SetProperty(x => x.ErasedAt, Now), ct);
    }

    public async Task<int> ProcessAsync(CancellationToken ct = default)
    {
        var cutoff = Now.AddMonths(-await settings.GetIntAsync(BusinessSettingKeys.ChatRetentionMonths, ct));
        int erased;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            erased = await EraseAsync(db.Set<ChatMessage>().Where(x => x.CreatedAt < cutoff), ct);
            await tx.CommitAsync(ct);
        }
        // Cleanup keeps running when chat is disabled. Claims prevent concurrent workers using the same job.
        var ids = await db.Set<ChatAttachment>().Where(x => x.DeletePending && x.DeletedAt == null && (x.NextDeleteAt == null || x.NextDeleteAt <= Now))
            .OrderBy(x => x.Id).Select(x => x.Id).Take(100).ToListAsync(ct);
        foreach (var id in ids)
        {
            if (await db.Set<ChatAttachment>().Where(x => x.Id == id && x.DeletedAt == null && (x.NextDeleteAt == null || x.NextDeleteAt <= Now))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextDeleteAt, Now.AddMinutes(5)).SetProperty(x => x.DeleteAttempts, x => x.DeleteAttempts + 1), ct) != 1) continue;
            var file = await db.Set<ChatAttachment>().AsNoTracking().SingleAsync(x => x.Id == id, ct);
            try
            {
                await storage.DeleteAsync(new(file.PublicId, file.ResourceType, file.DeliveryType), ct);
                await db.Set<ChatAttachment>().Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.DeletedAt, Now).SetProperty(x => x.PublicId, ""), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Retry chat attachment cleanup {AttachmentId}.", id);
                await db.Set<ChatAttachment>().Where(x => x.Id == id).ExecuteUpdateAsync(s =>
                    s.SetProperty(x => x.NextDeleteAt, Now.AddMinutes(Math.Min(1440, Math.Pow(2, Math.Min(file.DeleteAttempts, 11))))), ct);
            }
        }
        return erased;
    }
}

public sealed class ChatRetentionWorker(IServiceScopeFactory scopes, ILogger<ChatRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ChatPrivacy>().ProcessAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Chat retention failed."); }
    }
}

public sealed class ChatReportTarget(StoreDbContext db, ChatAccess access) : IReportTargetHandler
{
    public ReportTargetType Type => ReportTargetType.ChatMessage;
    public async Task EnsureReportableAsync(int targetId, ICurrentUserService reporter, CancellationToken ct)
    {
        await access.EnabledAsync(ct);
        var visible = access.Visible().Select(x => x.Id);
        var m = await db.Set<ChatMessage>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == targetId && visible.Contains(x.ConversationId)
            && !x.IsHidden && x.ErasedAt == null, ct) ?? throw new NotFoundException("Không tìm thấy tin nhắn.");
        if (m.SenderUserId == reporter.UserId || m.Kind is ChatSenderKind.System or ChatSenderKind.Bot)
            throw new BadRequestException("Không báo cáo được tin nhắn này.");
    }
    public async Task OnAcceptedAsync(int targetId, CancellationToken ct)
    {
        var m = await db.Set<ChatMessage>().SingleOrDefaultAsync(x => x.Id == targetId, ct);
        if (m != null) m.IsHidden = true; // caller SaveChanges with the report
    }
    public Task<int?> AffectedUserIdAsync(int targetId, CancellationToken ct) =>
        db.Set<ChatMessage>().Where(x => x.Id == targetId).Select(x => x.SenderUserId).SingleOrDefaultAsync(ct);
}
