using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

public record ChatMessageSent(int MessageId) : DomainEvent;
public record ChatChanged(int ConversationId, string Kind, int ActorUserId) : DomainEvent;

[Authorize]
public sealed class ChatHub(ChatAccess access, ChatAudience audience, ICurrentUserService user, TimeProvider time) : Hub
{
    public const string Path = "/hubs/chat";
    public async Task Join(int conversationId)
    {
        await access.EnabledAsync(Context.ConnectionAborted);
        if (!await access.Visible().AnyAsync(x => x.Id == conversationId, Context.ConnectionAborted))
            throw new HubException("Không tìm thấy hội thoại.");
        // Delivery uses current per-user permissions, never a long-lived conversation group.
    }
    public async Task Typing(int conversationId)
    {
        await Join(conversationId);
        if (!await access.Visible().AnyAsync(x => x.Id == conversationId && x.Status != ChatStatus.Closed &&
                ((x.CustomerUserId == user.UserId && x.BlockedAt == null) || x.AssignedUserId == user.UserId || user.IsInRole("Admin")), Context.ConnectionAborted))
            throw new HubException("Không thể gửi trạng thái đang gõ.");
        var now = time.GetUtcNow();
        if (Context.Items.TryGetValue("chat-typing-at", out var last) && last is DateTimeOffset at && now - at < TimeSpan.FromSeconds(2)) return;
        Context.Items["chat-typing-at"] = now;
        var ids = await audience.RecipientsAsync(conversationId, Context.ConnectionAborted);
        await Clients.Users(ids.Where(x => x != user.UserId).Select(x => x.ToString()).ToList())
            .SendAsync("typing", new { conversationId, userId = user.UserId }, Context.ConnectionAborted);
    }
}

public sealed class ChatAudience(StoreDbContext db, ChatAccess access)
{
    public async Task<List<int>> RecipientsAsync(int id, CancellationToken ct)
    {
        var c = await db.Set<ChatConversation>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.CustomerUserId != null, ct);
        if (c == null) return [];
        var staff = access.StaffIds(c.StoreId);
        if (c.AssignedUserId is { } assigned && await staff.AnyAsync(x => x == assigned, ct)) staff = staff.Where(x => x == assigned);
        var recipients = await staff.ToListAsync(ct);
        recipients.Add(c.CustomerUserId!.Value);
        return recipients.Distinct().ToList();
    }
}

public sealed class ChatEventHandler(StoreDbContext db, ChatAudience audience, INotificationPublisher notifications,
    IHubContext<ChatHub> hub, IBusinessSettingsService settings) : IDomainEventHandler<ChatMessageSent>, IDomainEventHandler<ChatChanged>
{
    public async Task HandleAsync(ChatMessageSent e, CancellationToken ct)
    {
        if (await settings.GetIntAsync(BusinessSettingKeys.ChatEnabled, ct) != 1) return;
        var m = await db.Set<ChatMessage>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == e.MessageId && !x.IsHidden && x.ErasedAt == null, ct);
        if (m == null) return;
        var ids = await audience.RecipientsAsync(m.ConversationId, ct);
        ids.RemoveAll(x => x == m.SenderUserId);
        if (m.Kind is ChatSenderKind.System or ChatSenderKind.Bot)
        {
            var customer = await db.Set<ChatConversation>().Where(x => x.Id == m.ConversationId).Select(x => x.CustomerUserId).SingleAsync(ct);
            ids = ids.Where(x => x == customer).ToList();
        }
        var hint = new { conversationId = m.ConversationId, messageId = m.Id, kind = "message" };
        // No message text, names, context or attachment links in durable notification/outbox payloads.
        await notifications.PublishAsync(new NotificationRequest($"chat-message:{m.Id}", NotificationTypes.ChatMessage,
            "Tin nhắn hỗ trợ mới", "Bạn có tin nhắn mới trong hội thoại hỗ trợ.", ids, hint), ct);
        await hub.Clients.Users(ids.Select(x => x.ToString()).ToList()).SendAsync("changed", hint, ct);
    }
    public async Task HandleAsync(ChatChanged e, CancellationToken ct)
    {
        if (await settings.GetIntAsync(BusinessSettingKeys.ChatEnabled, ct) != 1) return;
        var ids = await audience.RecipientsAsync(e.ConversationId, ct);
        await hub.Clients.Users(ids.Select(x => x.ToString()).ToList())
            .SendAsync("changed", new { conversationId = e.ConversationId, kind = e.Kind }, ct);
    }
}
