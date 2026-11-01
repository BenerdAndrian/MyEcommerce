using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

public sealed partial class ChatService
{
    public async Task<ChatMessageDto> SendMineAsync(ChatSendDto dto, CancellationToken ct = default)
    {
        await access.EnabledAsync(ct);
        var c = await db.Set<ChatConversation>().SingleOrDefaultAsync(x => x.CustomerUserId == user.UserId, ct);
        if (c == null)
        {
            // Created dormant (Closed): a first send that fails validation leaves no empty Pending row in the staff
            // queue; the first accepted message reopens it like any closed conversation.
            c = new() { CustomerUserId = user.UserId, Status = ChatStatus.Closed, CreatedAt = Now, OpenedAt = Now, LastMessageAt = Now };
            db.Add(c);
            await db.SaveChangesAsync(ct); // unique CustomerUserId arbitrates simultaneous first messages
        }
        return await SendAsync(c.Id, dto, false, ct);
    }

    public Task<ChatMessageDto> SendStaffAsync(int id, ChatSendDto dto, CancellationToken ct = default) => SendAsync(id, dto, true, ct);

    private async Task<ChatMessageDto> SendAsync(int id, ChatSendDto dto, bool staff, CancellationToken ct)
    {
        if (staff) await access.StaffAsync(ct); else await access.EnabledAsync(ct);
        var c = await FindAsync(id, staff, ct);
        if (!staff && c.CustomerUserId != user.UserId) throw new ForbiddenException("Không phải hội thoại của bạn.");
        if (staff) EnsureHandler(c);
        if (dto.ClientKey == Guid.Empty) throw new BadRequestException("Cần ClientKey để gửi tin nhắn.");
        var text = dto.Text?.Trim() ?? "";
        var files = dto.Files ?? [];
        if (text.Length > 4000 || (text.Length == 0 && files.Count == 0))
            throw new BadRequestException("Tin nhắn cần nội dung hoặc ảnh; nội dung tối đa 4000 ký tự.");
        var prepared = await PrepareFilesAsync(files, ct);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            sender = user.UserId, staff, text, dto.ContextKind, dto.ContextId,
            files = prepared.Select(x => new { x.Format, x.Hash, x.File.Length })
        }))));
        var replay = await ReplayAsync(id, dto.ClientKey, hash, ct);
        if (replay != null) return replay;
        EnsureCanSend(c, staff);
        var context = await contexts.ResolveAsync(c.CustomerUserId!.Value, dto.ContextKind, dto.ContextId, ct);
        var window = ChatRateRules.Window(Now);
        var limit = await settings.GetIntAsync(BusinessSettingKeys.ChatMessagesPerMinute, ct);
        if (await db.Set<ChatRateCounter>().AnyAsync(x => x.UserId == user.UserId && x.WindowAt == window && x.Count >= limit, ct))
            throw new ChatRateLimitException();
        var uploaded = new List<ChatAttachment>();
        var committed = false;
        try
        {
            // Validate ownership, context, all file types and sizes before the first external upload.
            foreach (var f in prepared)
            {
                await using var stream = f.File.OpenReadStream();
                var stored = await storage.UploadAsync(stream, $"chat.{f.Format}", f.Format, "chat", ct);
                uploaded.Add(new ChatAttachment { PublicId = stored.PublicId, ResourceType = stored.ResourceType,
                    DeliveryType = stored.DeliveryType, ContentType = f.File.ContentType.ToLowerInvariant(), SizeBytes = f.File.Length });
            }
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            // Refresh after HTTP so assignment/block/routing changes cannot be overwritten by this request.
            await db.Entry(c).ReloadAsync(ct);
            c = await LockAsync(id, staff, ct);
            if (staff) EnsureHandler(c);
            EnsureCanSend(c, staff);
            replay = await ReplayAsync(id, dto.ClientKey, hash, ct);
            if (replay != null)
            {
                await tx.RollbackAsync(ct);
                await tx.DisposeAsync();
                await CleanupUnsentAsync(uploaded);
                return replay;
            }
            context = await contexts.ResolveAsync(c.CustomerUserId!.Value, dto.ContextKind, dto.ContextId, ct);
            await ConsumeRateAsync(ct);
            if (!staff)
            {
                var reopened = c.Status == ChatStatus.Closed;
                if (reopened)
                {
                    c.Status = ChatStatus.Pending; c.AssignedUserId = null; c.OpenedAt = Now;
                    c.ClosedAt = null; c.FirstReplyAt = null;
                }
                if (c.AssignedUserId is { } assigned && !await access.CanStaffAsync(assigned, c.StoreId, ct))
                { c.AssignedUserId = null; c.Status = ChatStatus.Pending; }
                c.StoreId = ChatRoutingRules.Queue(c.StoreId, c.AssignedUserId != null, reopened, context);
            }
            else if (c.FirstReplyAt == null) c.FirstReplyAt = Now;
            c.LastMessageAt = Now;
            var message = new ChatMessage
            {
                ConversationId = id, SenderUserId = user.UserId, Kind = staff ? ChatSenderKind.Staff : ChatSenderKind.Customer,
                ClientKey = dto.ClientKey, RequestHash = hash, Text = text, ContextKind = context?.Kind, ContextId = context?.Id,
                CreatedAt = Now, Attachments = uploaded
            };
            db.Add(message);
            await db.SaveChangesAsync(ct);
            outbox.Add(new ChatMessageSent(message.Id));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            committed = true;
            return MessageDto(message);
        }
        catch
        {
            if (!committed) await CleanupUnsentAsync(uploaded);
            throw;
        }
    }

    private void EnsureCanSend(ChatConversation c, bool staff)
    {
        if (c.CustomerUserId == null) throw new NotFoundException("Hội thoại đã được ẩn danh.");
        if (!staff && c.BlockedAt != null) throw new ForbiddenException("Bạn đã bị chặn gửi tin nhắn.");
        if (staff && c.Status != ChatStatus.Open) throw new ConflictException("Cần nhận hội thoại trước khi trả lời.");
    }

    private async Task<ChatMessageDto?> ReplayAsync(int id, Guid key, string hash, CancellationToken ct)
    {
        var prior = await db.Set<ChatMessage>().AsNoTracking().Include(x => x.Attachments)
            .SingleOrDefaultAsync(x => x.ConversationId == id && x.ClientKey == key, ct);
        if (prior == null) return null;
        if (prior.RequestHash != hash) throw new ConflictException("ClientKey đã được dùng cho nội dung khác.");
        return MessageDto(prior);
    }

    private async Task ConsumeRateAsync(CancellationToken ct)
    {
        var max = await settings.GetIntAsync(BusinessSettingKeys.ChatMessagesPerMinute, ct);
        var window = ChatRateRules.Window(Now);
        if (!await db.Set<ChatRateCounter>().AnyAsync(x => x.UserId == user.UserId, ct))
        { db.Add(new ChatRateCounter { UserId = user.UserId }); await db.SaveChangesAsync(ct); }
        if (await db.Set<ChatRateCounter>().Where(x => x.UserId == user.UserId && (x.WindowAt != window || x.Count < max))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Count, x => x.WindowAt == window ? x.Count + 1 : 1)
                .SetProperty(x => x.WindowAt, window), ct) != 1)
            throw new ChatRateLimitException();
    }

    private sealed record PreparedFile(IFormFile File, string Format, string Hash);
    private async Task<List<PreparedFile>> PrepareFilesAsync(List<IFormFile> files, CancellationToken ct)
    {
        var count = await settings.GetIntAsync(BusinessSettingKeys.ChatMaxImages, ct);
        var maxBytes = await settings.GetIntAsync(BusinessSettingKeys.ChatImageMaxMb, ct) * 1024L * 1024L;
        if (files.Count > count) throw new BadRequestException($"Tối đa {count} ảnh mỗi tin nhắn.");
        var prepared = new List<PreparedFile>();
        foreach (var file in files)
        {
            if (file.Length <= 0 || file.Length > maxBytes) throw new BadRequestException("Ảnh rỗng hoặc vượt dung lượng cho phép.");
            await using var input = file.OpenReadStream();
            var header = new byte[12];
            var read = await input.ReadAtLeastAsync(header, header.Length, false, ct);
            var format = ChatImageRules.Format(file.ContentType, header.AsSpan(0, read));
            await using var hashed = file.OpenReadStream();
            prepared.Add(new(file, format, Convert.ToHexString(await SHA256.HashDataAsync(hashed, ct))));
        }
        return prepared;
    }

    private async Task CleanupUnsentAsync(List<ChatAttachment> files)
    {
        // Save failure compensation: preserve failed deletions as durable jobs, without message visibility.
        db.ChangeTracker.Clear();
        foreach (var file in files)
        {
            try { await storage.DeleteAsync(new(file.PublicId, file.ResourceType, file.DeliveryType), CancellationToken.None); }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Chat attachment cleanup deferred.");
                file.Id = 0; file.MessageId = null; file.Message = null; file.DeletePending = true;
                db.Add(file);
            }
        }
        if (db.ChangeTracker.HasChanges())
            try { await db.SaveChangesAsync(CancellationToken.None); }
            catch (Exception ex) { logger.LogError(ex, "Unable to persist chat attachment cleanup jobs."); }
    }

    public async Task<object> DownloadAsync(int attachmentId, CancellationToken ct = default)
    {
        await access.EnabledAsync(ct);
        var visible = access.Visible().Select(x => x.Id);
        var file = await db.Set<ChatAttachment>().AsNoTracking().Where(x => x.Id == attachmentId && !x.DeletePending && x.DeletedAt == null &&
            x.Message != null && !x.Message.IsHidden && x.Message.ErasedAt == null && visible.Contains(x.Message.ConversationId))
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Không tìm thấy ảnh chat.");
        var expires = Now.AddMinutes(await settings.GetIntAsync(BusinessSettingKeys.ChatDownloadMinutes, ct));
        return new { url = storage.CreateDownloadUrl(new(file.PublicId, file.ResourceType, file.DeliveryType), "chat-image", expires), expiresAt = expires };
    }
}

public sealed class ChatRateLimitException() : RateLimitExceededException("Bạn gửi tin nhắn quá nhanh. Vui lòng thử lại sau một phút.") { }

// Per-minute quota window. Read the clock once: two reads of Now gave an unaligned, ever-changing window
// (the limit never triggered with a real clock — found 2026-11-01).
public static class ChatRateRules
{
    public static DateTime Window(DateTime utcNow) =>
        new(utcNow.Ticks - utcNow.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);
}

// CH3 routing of a customer message (null = brand queue).
public static class ChatRoutingRules
{
    public static int? Queue(int? currentStoreId, bool claimed, bool reopened, ChatContext? context)
    {
        // A claimed conversation stays with its handler's queue until an explicit transfer.
        if (claimed) return currentStoreId;
        // A store-bound context (reservation, pick-up order, store) moves it to that store's queue.
        if (context?.StoreId != null) return context.StoreId;
        // A new topic after closing starts in the brand queue; otherwise a store-less context (product…) keeps the queue.
        return reopened ? null : currentStoreId;
    }
}

public static class ChatImageRules
{
    public static string Format(string? contentType, ReadOnlySpan<byte> bytes)
    {
        var type = contentType?.ToLowerInvariant();
        if (type == "image/png" && bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "png";
        if (type == "image/jpeg" && bytes.StartsWith(new byte[] { 255, 216, 255 })) return "jpg";
        if (type == "image/gif" && (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8))) return "gif";
        if (type == "image/webp" && bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8)) return "webp";
        throw new BadRequestException("Chỉ nhận ảnh PNG, JPEG, GIF hoặc WebP có nội dung đúng định dạng.");
    }
}
