using ef;
using Microsoft.EntityFrameworkCore;

public record ChatReply(string Text, DateTime? ExpectedReplyAt, ChatSenderKind Kind = ChatSenderKind.System);
public interface IChatResponder
{
    Task<ChatReply?> RespondAsync(ChatConversation conversation, ChatMessage incoming, DateTime now, CancellationToken ct);
}

public static class ChatHoursRules
{
    // Minute windows are [open, close); overnight windows belong to the day on which they open.
    public static bool IsOpen(ChatSchedule schedule, DateTime utc)
    {
        var local = utc.AddMinutes(schedule.UtcOffsetMinutes);
        for (var day = -1; day <= 0; day++)
        {
            var date = local.Date.AddDays(day);
            if ((schedule.DaysMask & (1 << (int)date.DayOfWeek)) == 0) continue;
            var start = date.AddMinutes(schedule.OpenMinute);
            var end = date.AddMinutes(schedule.CloseMinute);
            if (end <= start) end = end.AddDays(1);
            if (local >= start && local < end) return true;
        }
        return false;
    }

    public static DateTime? NextOpen(ChatSchedule schedule, DateTime utc)
    {
        var local = utc.AddMinutes(schedule.UtcOffsetMinutes);
        for (var day = 0; day <= 7; day++)
        {
            var date = local.Date.AddDays(day);
            var start = date.AddMinutes(schedule.OpenMinute);
            if ((schedule.DaysMask & (1 << (int)date.DayOfWeek)) != 0 && start > local)
                return DateTime.SpecifyKind(start.AddMinutes(-schedule.UtcOffsetMinutes), DateTimeKind.Utc);
        }
        return null;
    }
}

public sealed class BusinessHoursChatResponder(StoreDbContext db, IBusinessSettingsService settings) : IChatResponder
{
    public async Task<ChatReply?> RespondAsync(ChatConversation conversation, ChatMessage incoming, DateTime now, CancellationToken ct)
    {
        var schedule = await db.Set<ChatSchedule>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == 1, ct) ?? new ChatSchedule();
        if (ChatHoursRules.IsOpen(schedule, now)) return null;
        var cooldown = await settings.GetIntAsync(BusinessSettingKeys.ChatAutoReplyMinutes, ct);
        if (conversation.LastAutoReplyAt > now.AddMinutes(-cooldown)) return null;
        return new ChatReply(schedule.AutoReply, ChatHoursRules.NextOpen(schedule, now));
    }
}

// Responder executes after commit, outside the DB transaction. Future AI cannot hold the send transaction open.
public sealed class ChatAutoReplyHandler(StoreDbContext db, IChatResponder responder, IBusinessSettingsService settings,
    IDomainEventOutbox outbox, TimeProvider time) : IDomainEventHandler<ChatMessageSent>
{
    public async Task HandleAsync(ChatMessageSent e, CancellationToken ct)
    {
        if (await settings.GetIntAsync(BusinessSettingKeys.ChatEnabled, ct) != 1) return;
        var incoming = await db.Set<ChatMessage>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == e.MessageId &&
            x.Kind == ChatSenderKind.Customer && x.ErasedAt == null && !x.IsHidden, ct);
        if (incoming == null || await db.Set<ChatMessage>().AnyAsync(x => x.ReplyToMessageId == incoming.Id, ct)) return;
        var c = await db.Set<ChatConversation>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == incoming.ConversationId &&
            x.CustomerUserId != null && x.BlockedAt == null && x.Status != ChatStatus.Closed, ct);
        if (c == null) return;
        var now = time.GetUtcNow().UtcDateTime;
        var reply = await responder.RespondAsync(c, incoming, now, ct);
        if (reply == null) return;
        if (reply.Kind is not (ChatSenderKind.System or ChatSenderKind.Bot) || string.IsNullOrWhiteSpace(reply.Text) || reply.Text.Length > 4000)
            throw new InvalidOperationException("Invalid chat responder result.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var cooldown = await settings.GetIntAsync(BusinessSettingKeys.ChatAutoReplyMinutes, ct);
        // Version guards concurrent deletion, human handling and another automatic reply; retry through the outbox.
        if (await db.Set<ChatConversation>().Where(x => x.Id == c.Id && x.Version == c.Version && x.CustomerUserId != null &&
                x.BlockedAt == null && x.Status != ChatStatus.Closed && (x.LastAutoReplyAt == null || x.LastAutoReplyAt <= now.AddMinutes(-cooldown)))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Version, x => x.Version + 1).SetProperty(x => x.LastAutoReplyAt, now), ct) != 1)
        {
            // Already replied or closed: nothing to do. A live version change may be retried without dropping the event.
            var current = await db.Set<ChatConversation>().AsNoTracking().SingleAsync(x => x.Id == c.Id, ct);
            if (current.CustomerUserId != null && current.BlockedAt == null && current.Status != ChatStatus.Closed &&
                (current.LastAutoReplyAt == null || current.LastAutoReplyAt <= now.AddMinutes(-cooldown)))
                throw new DbUpdateConcurrencyException("Chat changed while preparing an automatic reply.");
            return;
        }
        if (!await db.Set<ChatMessage>().AnyAsync(x => x.Id == incoming.Id && x.ErasedAt == null && !x.IsHidden, ct)) return;
        var message = new ChatMessage { ConversationId = c.Id, Kind = reply.Kind, Text = reply.Text, CreatedAt = now,
            ClientKey = Guid.NewGuid(), ReplyToMessageId = incoming.Id, ExpectedReplyAt = reply.ExpectedReplyAt };
        db.Add(message); await db.SaveChangesAsync(ct);
        outbox.Add(new ChatMessageSent(message.Id));
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
}
