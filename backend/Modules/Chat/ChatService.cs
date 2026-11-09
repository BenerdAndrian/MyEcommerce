using ef;
using es;
using Microsoft.EntityFrameworkCore;

public sealed partial class ChatService(StoreDbContext db, ICurrentUserService user, ChatAccess access,
    IBusinessSettingsService settings, IChatContextResolver contexts, IPrivateDocumentStorage storage,
    IDomainEventOutbox outbox, TimeProvider time, ILogger<ChatService> logger, IUserNameLookup userNames, IStoreDirectory stores)
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<ChatConversationDto?> MineAsync(CancellationToken ct = default)
    {
        await access.EnabledAsync(ct);
        var c = await db.Set<ChatConversation>().AsNoTracking().SingleOrDefaultAsync(x => x.CustomerUserId == user.UserId, ct);
        return c == null ? null : await ConversationDtoAsync(c, ct);
    }

    public async Task<ChatConversationDto> GetAsync(int id, CancellationToken ct = default)
    {
        await access.EnabledAsync(ct);
        return await ConversationDtoAsync(await FindAsync(id, false, ct), ct);
    }

    public async Task<List<ChatConversationDto>> QueueAsync(ChatStatus? status, int? storeId, int? beforeId, int take = 30, CancellationToken ct = default)
    {
        await access.StaffAsync(ct);
        if (status != null && !Enum.IsDefined(status.Value)) throw new BadRequestException("Trạng thái chat không hợp lệ.");
        var q = access.Visible(staffOnly: true).AsNoTracking();
        if (status != null) q = q.Where(x => x.Status == status);
        if (storeId != null) q = q.Where(x => x.StoreId == storeId);
        if (beforeId != null) q = q.Where(x => x.Id < beforeId);
        var rows = await q.OrderByDescending(x => x.Id).Take(Math.Clamp(take, 1, 100)).ToListAsync(ct);
        var result = new List<ChatConversationDto>();
        foreach (var row in rows) result.Add(await ConversationDtoAsync(row, ct));
        return result;
    }

    public async Task<ChatMessagePage> MessagesAsync(int id, int? beforeId = null, int take = 30, CancellationToken ct = default)
    {
        await access.EnabledAsync(ct);
        await FindAsync(id, false, ct);
        take = Math.Clamp(take, 1, 100);
        var q = db.Set<ChatMessage>().AsNoTracking().Where(x => x.ConversationId == id);
        if (beforeId != null) q = q.Where(x => x.Id < beforeId);
        var rows = await q.Include(x => x.Attachments).OrderByDescending(x => x.Id).Take(take + 1).ToListAsync(ct);
        var more = rows.Count > take;
        var page = rows.Take(take).Select(MessageDto).ToList();
        return new(page, more ? page[^1].Id : null);
    }

    public async Task ClaimAsync(int id, CancellationToken ct = default)
    {
        await access.StaffAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await LockAsync(id, true, ct);
        if (c.Status != ChatStatus.Pending || c.AssignedUserId != null)
            throw new ConflictException("Hội thoại đã được nhận hoặc đã đóng.");
        c.AssignedUserId = user.UserId; c.Status = ChatStatus.Open;
        Changed(c);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task TransferAsync(int id, ChatTransferDto dto, CancellationToken ct = default)
    {
        await access.StaffAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await LockAsync(id, true, ct);
        EnsureHandler(c);
        if (c.Status == ChatStatus.Closed) throw new ConflictException("Hội thoại đã đóng.");
        if (dto.StoreId != null && !await stores.ExistsAsync(dto.StoreId.Value, activeOnly: true, ct))
            throw new NotFoundException("Không tìm thấy cửa hàng.");
        if (dto.UserId != null && !await access.CanStaffAsync(dto.UserId.Value, dto.StoreId, ct))
            throw new BadRequestException("Người nhận chưa có quyền chat tại hàng chờ đích.");
        c.StoreId = dto.StoreId; c.AssignedUserId = dto.UserId;
        c.Status = dto.UserId == null ? ChatStatus.Pending : ChatStatus.Open;
        Changed(c);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task CloseAsync(int id, CancellationToken ct = default)
    {
        await access.StaffAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await LockAsync(id, true, ct);
        EnsureHandler(c);
        if (c.Status == ChatStatus.Closed) return;
        c.Status = ChatStatus.Closed; c.ClosedAt = Now;
        db.Add(new ChatResolution
        {
            ConversationId = c.Id, StoreId = c.StoreId, StaffUserId = user.UserId, ClosedAt = Now,
            FirstResponseSeconds = c.FirstReplyAt == null ? null : Seconds(c.FirstReplyAt.Value - c.OpenedAt),
            ResolutionSeconds = Seconds(Now - c.OpenedAt)
        });
        Changed(c);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task BlockAsync(int id, ChatBlockDto dto, CancellationToken ct = default)
    {
        access.Admin(); await access.EnabledAsync(ct);
        if (dto.Blocked && (string.IsNullOrWhiteSpace(dto.Reason) || dto.Reason.Trim().Length > 500))
            throw new BadRequestException("Cần lý do chặn, tối đa 500 ký tự.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await LockAsync(id, true, ct);
        c.BlockedAt = dto.Blocked ? Now : null; c.BlockReason = dto.Blocked ? dto.Reason!.Trim() : null;
        Changed(c);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task ReadAsync(int id, int messageId, CancellationToken ct = default)
    {
        await access.EnabledAsync(ct);
        // Read receipts only touch the caller's participant row: no conversation version bump, so a customer reading
        // never makes a concurrent staff claim / transfer / reply fail with a conflict.
        await FindAsync(id, false, ct);
        if (!await db.Set<ChatMessage>().AnyAsync(x => x.Id == messageId && x.ConversationId == id, ct))
            throw new NotFoundException("Không tìm thấy tin nhắn trong hội thoại.");
        if (!await db.Set<ChatParticipant>().AnyAsync(x => x.ConversationId == id && x.UserId == user.UserId, ct))
        { db.Add(new ChatParticipant { ConversationId = id, UserId = user.UserId }); await db.SaveChangesAsync(ct); }
        // ⚙️ Monotonic: a late, older receipt never moves the marker back (conditional update, no lost update).
        if (await db.Set<ChatParticipant>().Where(x => x.ConversationId == id && x.UserId == user.UserId && x.LastReadMessageId < messageId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastReadMessageId, messageId).SetProperty(x => x.ReadAt, Now), ct) == 1)
        {
            outbox.Add(new ChatChanged(id, "read", user.UserId));
            await db.SaveChangesAsync(ct);
        }
    }

    // Staff action on behalf of the conversation (reply, CH5 b booking): granted, current Open handler, not anonymised.
    internal async Task<ChatConversation> HandledAsync(int id, CancellationToken ct)
    {
        await access.StaffAsync(ct);
        var c = await FindAsync(id, true, ct);
        EnsureHandler(c);
        EnsureCanSend(c, true);
        return c;
    }

    private async Task<ChatConversation> FindAsync(int id, bool staff, CancellationToken ct) =>
        await access.Visible(staff).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Không tìm thấy hội thoại.");

    private async Task<ChatConversation> LockAsync(int id, bool staff, CancellationToken ct)
    {
        var c = await FindAsync(id, staff, ct);
        var version = c.Version;
        if (await access.Visible(staff).Where(x => x.Id == id && x.Version == version)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Version, version + 1), ct) != 1)
            throw new ConflictException("Hội thoại vừa thay đổi, vui lòng tải lại.");
        c.Version = version + 1;
        db.Entry(c).Property(x => x.Version).OriginalValue = c.Version;
        return c;
    }

    private void EnsureHandler(ChatConversation c)
    {
        if (!user.IsInRole("Admin") && c.AssignedUserId != user.UserId)
            throw new ForbiddenException("Chỉ người đang phụ trách hội thoại thực hiện được thao tác này.");
    }
    private void Changed(ChatConversation c) => outbox.Add(new ChatChanged(c.Id, "conversation", user.UserId));
    private static int Seconds(TimeSpan span) => (int)Math.Clamp(span.TotalSeconds, 0, int.MaxValue);
    private async Task<ChatConversationDto> ConversationDtoAsync(ChatConversation c, CancellationToken ct)
    {
        var reads = await db.Set<ChatParticipant>().AsNoTracking().Where(x => x.ConversationId == c.Id)
            .Select(x => new { x.UserId, x.LastReadMessageId }).ToListAsync(ct);
        var names = await db.Set<User>().AsNoTracking().Where(x => x.Id == c.CustomerUserId || x.Id == c.AssignedUserId)
            .Select(x => new { x.Id, x.UserName }).ToListAsync(ct);
        var last = await db.Set<ChatMessage>().AsNoTracking().Where(x => x.ConversationId == c.Id).OrderByDescending(x => x.Id)
            .Select(x => new { x.Id, x.Kind, x.Text, x.IsHidden, x.ErasedAt }).FirstOrDefaultAsync(ct);
        // Khách xem hội thoại của mình: không lộ tên tài khoản nhân viên
        var isCustomer = c.CustomerUserId == user.UserId;
        return new(c.Id, c.CustomerUserId, c.StoreId, c.AssignedUserId, c.Status, c.LastMessageAt, c.BlockedAt != null,
            reads.Where(x => x.UserId == user.UserId).Select(x => x.LastReadMessageId).SingleOrDefault(),
            reads.Where(x => x.UserId == c.CustomerUserId).Select(x => x.LastReadMessageId).SingleOrDefault(),
            reads.Where(x => x.UserId != c.CustomerUserId).Select(x => (int?)x.LastReadMessageId).Max() ?? 0,
            names.FirstOrDefault(x => x.Id == c.CustomerUserId)?.UserName,
            isCustomer ? null : names.FirstOrDefault(x => x.Id == c.AssignedUserId)?.UserName,
            last?.Id ?? 0,
            last == null || last.IsHidden || last.ErasedAt != null ? null : last.Text,
            last?.Kind);
    }
    internal static ChatMessageDto MessageDto(ChatMessage m) => new(m.Id, m.ConversationId, m.SenderUserId, m.Kind,
        m.IsHidden || m.ErasedAt != null ? null : m.Text, m.IsHidden || m.ErasedAt != null ? null : m.ContextKind,
        m.IsHidden || m.ErasedAt != null ? null : m.ContextId, m.CreatedAt, m.ExpectedReplyAt, m.IsHidden || m.ErasedAt != null,
        m.IsHidden || m.ErasedAt != null ? [] : m.Attachments.Where(x => !x.DeletePending && x.DeletedAt == null)
            .Select(x => new ChatAttachmentDto(x.Id, x.ContentType, x.SizeBytes)).ToList());
}
