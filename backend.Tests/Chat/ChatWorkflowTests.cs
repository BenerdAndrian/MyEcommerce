using System.Net;
using System.Net.Http.Json;
using System.Text;
using backend.Tests.Infrastructure;
using ef;
using es;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace backend.Tests.Chat;

public class ChatWorkflowTests
{
    private static ChatService Chat(IServiceProvider sp) => sp.GetRequiredService<ChatService>();
    private static ChatSendDto Send(string text = "Xin hỗ trợ") => new() { ClientKey = Guid.NewGuid(), Text = text };
    private static IFormFile Image() => new FormFile(new MemoryStream([137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4]), 0, 12, "Files", "private.png")
        { Headers = new HeaderDictionary(), ContentType = "image/png" };

    // Written before the first read (settings are cached): works in direct and HTTP mode alike.
    internal static async Task SetAsync(StoreDbContext db, string key, int value)
    {
        db.Set<BusinessSetting>().Add(new() { Key = key, Value = value.ToString(), UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }

    // Fixed clock: per-minute quota tests must not straddle a wall-clock minute.
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2030, 1, 1, 10, 0, 30, TimeSpan.Zero);
    }

    private static async Task<(int Customer, int Other, int Agent, int Store)> SetupAsync(AppHarness app)
    {
        app.ActAs(1, "Admin");
        await using var db = app.CreateDbContext();
        await SetAsync(db, BusinessSettingKeys.ChatEnabled, 1);
        var role = await db.Set<Role>().SingleAsync(x => x.RoleName == "Customer");
        var users = Enumerable.Range(0, 3).Select(i => new User
        {
            UserName = $"chat-{Guid.NewGuid():N}", Email = $"chat-{Guid.NewGuid():N}@example.com",
            RoleID = role.Id, HashedPassword = PasswordHashing.DisabledPasswordMarker, CreatedAt = DateTime.UtcNow
        }).ToList();
        db.AddRange(users);
        var store = new Store { Code = "CHAT", Name = "Chat store", WarehouseId = 1, CreatedAt = DateTime.UtcNow };
        db.Add(store); await db.SaveChangesAsync();
        return (users[0].Id, users[1].Id, users[2].Id, store.Id);
    }

    [Fact]
    public async Task Disabled_by_default_and_admin_only_configuration()
    {
        await using var app = new AppHarness();
        app.ActAs(3, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Chat(sp).MineAsync()));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Chat(sp).GrantAsync(new() { UserId = 3 })));
        await SetupAsync(app);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Chat(sp).GrantAsync(new() { RoleName = "Customer" })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Chat(sp).GrantAsync(new() { RoleName = "Admin", UserId = 1 })));
    }

    [Fact]
    public async Task One_conversation_replay_paging_read_and_reopen_keep_history()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        app.ActAs(s.Customer, "Customer");
        var request = Send();
        var first = await app.RunAsync(sp => Chat(sp).SendMineAsync(request));
        Assert.Equal(first.Id, (await app.RunAsync(sp => Chat(sp).SendMineAsync(request))).Id);
        request.Text = "different";
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Chat(sp).SendMineAsync(request)));
        var second = await app.RunAsync(sp => Chat(sp).SendMineAsync(Send("Next")));
        var page = await app.RunAsync(sp => Chat(sp).MessagesAsync(first.ConversationId, take: 1));
        Assert.Equal(second.Id, Assert.Single(page.Items).Id);
        Assert.Equal(second.Id, page.NextBeforeId);
        Assert.Equal(first.Id, Assert.Single((await app.RunAsync(sp => Chat(sp).MessagesAsync(first.ConversationId, page.NextBeforeId))).Items).Id);
        await app.RunAsync(sp => Chat(sp).ReadAsync(first.ConversationId, second.Id));
        await app.RunAsync(sp => Chat(sp).ReadAsync(first.ConversationId, first.Id));
        Assert.Equal(second.Id, (await app.RunAsync(sp => Chat(sp).MineAsync()))!.LastReadMessageId);
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Chat(sp).ClaimAsync(first.ConversationId));
        await app.RunAsync(sp => Chat(sp).SendStaffAsync(first.ConversationId, Send("Staff reply")));
        await app.RunAsync(sp => Chat(sp).CloseAsync(first.ConversationId));
        await app.RunAsync(sp => Chat(sp).CloseAsync(first.ConversationId));
        app.ActAs(s.Customer, "Customer");
        var reopened = await app.RunAsync(sp => Chat(sp).SendMineAsync(Send("New question")));
        Assert.Equal(first.ConversationId, reopened.ConversationId);
        Assert.Equal(ChatStatus.Pending, (await app.RunAsync(sp => Chat(sp).MineAsync()))!.Status);
        await using var db = app.CreateDbContext();
        Assert.Equal(1, await db.Set<ChatConversation>().CountAsync());
        Assert.Equal(1, await db.Set<ChatResolution>().CountAsync());
        Assert.NotNull((await db.Set<ChatResolution>().SingleAsync()).FirstResponseSeconds);

        // Số liệu theo nhân viên có tên đăng nhập (màn cấu hình chat không chỉ hiện "#id") — 2026-11-07
        app.ActAs(1, "Admin");
        var metrics = System.Text.Json.JsonSerializer.SerializeToElement(await app.RunAsync(sp => Chat(sp).MetricsAsync(null, null)));
        var row = Assert.Single(metrics.GetProperty("closed").EnumerateArray());
        Assert.Equal(1, row.GetProperty("staffUserId").GetInt32());
        Assert.Equal((await db.Set<es.User>().SingleAsync(x => x.Id == 1)).UserName, row.GetProperty("staffUserName").GetString());
    }

    [Fact]
    public async Task Staff_queue_shows_customer_handler_and_last_message_but_customer_never_sees_staff_name()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        app.ActAs(s.Customer, "Customer");
        var sent = await app.RunAsync(sp => Chat(sp).SendMineAsync(Send("Đơn của tôi chưa giao")));

        app.ActAs(1, "Admin");
        var row = Assert.Single(await app.RunAsync(sp => Chat(sp).QueueAsync(ChatStatus.Pending, null, null)),
            x => x.Id == sent.ConversationId);
        await using (var db = app.CreateDbContext())
            Assert.Equal(await db.Set<User>().Where(x => x.Id == s.Customer).Select(x => x.UserName).SingleAsync(), row.CustomerName);
        Assert.Null(row.AssignedUserName);
        Assert.Equal(sent.Id, row.LastMessageId);
        Assert.Equal("Đơn của tôi chưa giao", row.LastMessageText);
        Assert.Equal(ChatSenderKind.Customer, row.LastMessageKind);
        Assert.True(row.LastMessageId > row.LastReadMessageId);

        await app.RunAsync(sp => Chat(sp).ClaimAsync(sent.ConversationId));
        var reply = await app.RunAsync(sp => Chat(sp).SendStaffAsync(sent.ConversationId, Send("Shop kiểm tra ngay")));
        var claimed = await app.RunAsync(sp => Chat(sp).GetAsync(sent.ConversationId));
        Assert.NotNull(claimed.AssignedUserName);
        Assert.Equal(reply.Id, claimed.LastMessageId);
        Assert.Equal(ChatSenderKind.Staff, claimed.LastMessageKind);

        app.ActAs(s.Customer, "Customer");
        var mine = await app.RunAsync(sp => Chat(sp).MineAsync());
        Assert.NotNull(mine);
        Assert.Null(mine.AssignedUserName);
        Assert.Equal("Shop kiểm tra ngay", mine.LastMessageText);
    }

    [Fact]
    public async Task Ownership_context_validation_and_store_permissions_are_enforced()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        int reservationId;
        await using (var db = app.CreateDbContext())
        {
            var reservation = new DineInReservation { CustomerUserId = s.Other, StoreId = s.Store, CreatedByUserId = 1,
                GuestName = "Other", Phone = "0900000000", IdempotencyKey = "chat-context", StartsAt = DateTime.UtcNow, EndsAt = DateTime.UtcNow.AddHours(1) };
            db.Add(reservation); await db.SaveChangesAsync(); reservationId = reservation.Id;
        }
        app.ActAs(s.Customer, "Customer");
        var bad = Send(); bad.ContextKind = ChatContextKind.Reservation; bad.ContextId = reservationId; bad.Files = [Image()];
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Chat(sp).SendMineAsync(bad)));
        Assert.Empty(app.Documents.Stored);
        app.ActAs(1, "Admin");
        Assert.Empty(await app.RunAsync(sp => Chat(sp).QueueAsync(ChatStatus.Pending, null, null))); // failed first send: no empty queue row
        app.ActAs(s.Customer, "Customer");
        var request = Send(); request.ContextKind = ChatContextKind.Store; request.ContextId = s.Store;
        var message = await app.RunAsync(sp => Chat(sp).SendMineAsync(request));
        Assert.Equal(s.Store, (await app.RunAsync(sp => Chat(sp).MineAsync()))!.StoreId);
        app.ActAs(s.Other, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Chat(sp).MessagesAsync(message.ConversationId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Chat(sp).ReadAsync(message.ConversationId, message.Id)));
        app.ActAs(1, "Admin");
        var grant = await app.RunAsync(sp => Chat(sp).GrantAsync(new() { UserId = s.Agent }));
        app.ActAs(s.Agent, "Customer");
        Assert.Empty(await app.RunAsync(sp => Chat(sp).QueueAsync(null, null, null)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Chat(sp).ClaimAsync(message.ConversationId)));
        app.ActAs(1, "Admin");
        var storeGrant = await app.RunAsync(sp => Chat(sp).GrantAsync(new() { UserId = s.Agent, StoreId = s.Store }));
        // Danh sách quyền hiện tên nhân viên thay vì #id
        var agentName = await TestFixtures.UserNameAsync(app, s.Agent);
        Assert.All(await app.RunAsync(sp => Chat(sp).GrantsAsync()), x => Assert.Equal((s.Agent, agentName), (x.UserId, x.UserName)));
        app.ActAs(s.Agent, "Customer");
        await app.RunAsync(sp => Chat(sp).ClaimAsync(message.ConversationId));
        await app.RunAsync(sp => Chat(sp).SendStaffAsync(message.ConversationId, Send("Hello")));
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Chat(sp).RevokeAsync(storeGrant.Id));
        app.ActAs(s.Agent, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Chat(sp).GetAsync(message.ConversationId)));
    }

    [Fact]
    public async Task Conditional_claim_rejects_a_stale_competing_scope_and_transfer_changes_access()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        app.ActAs(s.Customer, "Customer");
        var m = await app.RunAsync(sp => Chat(sp).SendMineAsync(Send()));
        app.ActAs(1, "Admin");
        await using var stale = app.CreateScope();
        await stale.ServiceProvider.GetRequiredService<StoreDbContext>().Set<ChatConversation>().SingleAsync(x => x.Id == m.ConversationId);
        await app.RunAsync(sp => Chat(sp).ClaimAsync(m.ConversationId));
        await Assert.ThrowsAsync<ConflictException>(() => Chat(stale.ServiceProvider).ClaimAsync(m.ConversationId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Chat(sp).TransferAsync(m.ConversationId, new() { UserId = s.Agent })));
        await app.RunAsync(sp => Chat(sp).GrantAsync(new() { UserId = s.Agent, StoreId = s.Store }));
        await app.RunAsync(sp => Chat(sp).TransferAsync(m.ConversationId, new() { UserId = s.Agent, StoreId = s.Store }));
        app.ActAs(s.Agent, "Customer");
        Assert.Equal(s.Agent, (await app.RunAsync(sp => Chat(sp).GetAsync(m.ConversationId))).AssignedUserId);
        await app.RunAsync(sp => Chat(sp).CloseAsync(m.ConversationId));
    }

    [Fact]
    public async Task Private_attachments_validate_before_upload_replay_and_authorize_download()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        app.ActAs(s.Customer, "Customer");
        var bad = Send(); bad.Files = [Image(), new FormFile(new MemoryStream("not an image"u8.ToArray()), 0, 12, "Files", "fake.png")
            { Headers = new HeaderDictionary(), ContentType = "image/png" }];
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Chat(sp).SendMineAsync(bad)));
        Assert.Empty(app.Documents.Stored);
        var request = Send("Private photo"); request.Files = [Image()];
        var message = await app.RunAsync(sp => Chat(sp).SendMineAsync(request));
        var fileId = Assert.Single(message.Attachments).Id;
        Assert.Single(app.Documents.Stored);
        Assert.Equal(message.Id, (await app.RunAsync(sp => Chat(sp).SendMineAsync(request))).Id);
        Assert.Single(app.Documents.Stored);
        Assert.Contains("expires", System.Text.Json.JsonSerializer.Serialize(await app.RunAsync(sp => Chat(sp).DownloadAsync(fileId))));
        app.ActAs(s.Other, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Chat(sp).DownloadAsync(fileId)));
    }

    [Fact]
    public async Task Failed_save_compensates_upload_and_failed_cleanup_is_retried_durably()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        app.ActAs(s.Customer, "Customer");
        await app.RunAsync(sp => Chat(sp).SendMineAsync(Send()));
        app.Documents.FailDelete = true;
        app.SaveFailure.FailNextSave = true;
        var dto = Send("must not persist"); dto.Files = [Image()];
        await Assert.ThrowsAnyAsync<Exception>(() => app.RunAsync(sp => Chat(sp).SendMineAsync(dto)));
        await using (var db = app.CreateDbContext())
        {
            Assert.False(await db.Set<ChatMessage>().AnyAsync(x => x.ClientKey == dto.ClientKey));
            var job = await db.Set<ChatAttachment>().SingleAsync();
            Assert.True(job.DeletePending); Assert.Null(job.MessageId);
        }
        app.Documents.FailDelete = false;
        await app.RunAsync(sp => sp.GetRequiredService<ChatPrivacy>().ProcessAsync());
        Assert.Empty(app.Documents.Stored);
    }

    [Fact]
    public async Task Blocking_and_rate_limit_are_effective_and_replay_does_not_spend_quota()
    {
        await using var app = AppHarness.WithServices(null, x => x.Replace(ServiceDescriptor.Singleton<TimeProvider>(new FixedClock())));
        var s = await SetupAsync(app);
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.ChatMessagesPerMinute, 1, "Quota test"));
        app.ActAs(s.Customer, "Customer");
        var dto = Send();
        var m = await app.RunAsync(sp => Chat(sp).SendMineAsync(dto));
        Assert.Equal(m.Id, (await app.RunAsync(sp => Chat(sp).SendMineAsync(dto))).Id);
        await Assert.ThrowsAsync<ChatRateLimitException>(() => app.RunAsync(sp => Chat(sp).SendMineAsync(Send())));
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Chat(sp).BlockAsync(m.ConversationId, new() { Blocked = true, Reason = "Spam" }));
        app.ActAs(s.Customer, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Chat(sp).SendMineAsync(Send())));
        Assert.Single((await app.RunAsync(sp => Chat(sp).MessagesAsync(m.ConversationId))).Items);
    }

    [Fact]
    public async Task Outside_hours_reply_is_throttled_and_outbox_notifications_do_not_contain_private_text()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        await app.RunAsync(sp => Chat(sp).SetScheduleAsync(new() { DaysMask = 0, AutoReply = "Ngoài giờ hỗ trợ" }));
        app.ActAs(s.Customer, "Customer");
        var first = await app.RunAsync(sp => Chat(sp).SendMineAsync(Send("sensitive contents")));
        await app.RunAsync(sp => Chat(sp).SendMineAsync(Send("another question")));
        // Auto-reply runs from the outbox after commit (pass 1); its own notification is a new event (pass 2).
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync(100));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync(100));
        var page = await app.RunAsync(sp => Chat(sp).MessagesAsync(first.ConversationId));
        Assert.Single(page.Items, x => x.Kind == ChatSenderKind.System);
        await using var db = app.CreateDbContext();
        var notifications = await db.Notifications.Where(x => x.NotificationType == NotificationTypes.ChatMessage).ToListAsync();
        Assert.Equal(3, notifications.Count);
        Assert.All(notifications, n => Assert.DoesNotContain("sensitive contents", n.Message));
        Assert.All(await db.Set<DomainEventOutboxMessage>().ToListAsync(), e => Assert.DoesNotContain("sensitive contents", e.Payload));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync(100));
        Assert.Equal(3, await db.Notifications.CountAsync(x => x.NotificationType == NotificationTypes.ChatMessage));
    }

    [Fact]
    public void Business_hours_support_overnight_windows_and_next_opening()
    {
        var s = new ChatSchedule { UtcOffsetMinutes = 420, DaysMask = 1 << (int)DayOfWeek.Monday, OpenMinute = 22 * 60, CloseMinute = 2 * 60 };
        var monday = new DateTime(2026, 11, 2, 16, 0, 0, DateTimeKind.Utc); // Monday 23:00 local
        Assert.True(ChatHoursRules.IsOpen(s, monday));
        Assert.True(ChatHoursRules.IsOpen(s, monday.AddHours(2)));
        Assert.False(ChatHoursRules.IsOpen(s, monday.AddHours(3)));
        Assert.Equal(monday.AddDays(7).AddHours(-1), ChatHoursRules.NextOpen(s, monday.AddHours(3)));
    }

    [Fact]
    public void Rate_window_is_the_start_of_the_minute()
    {
        var t = new DateTime(2026, 11, 1, 10, 0, 59, 900, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc), ChatRateRules.Window(t));
        Assert.Equal(ChatRateRules.Window(t), ChatRateRules.Window(t.AddSeconds(-59)));
    }

    [Fact]
    public void Routing_keeps_claimed_queue_follows_store_context_and_resets_on_reopen()
    {
        var store = new ChatContext(ChatContextKind.Store, 9, 9);
        var product = new ChatContext(ChatContextKind.Product, 5, null);
        Assert.Equal(3, ChatRoutingRules.Queue(3, claimed: true, reopened: false, store));
        Assert.Equal(9, ChatRoutingRules.Queue(3, claimed: false, reopened: false, store));
        Assert.Equal(3, ChatRoutingRules.Queue(3, claimed: false, reopened: false, product));
        Assert.Null(ChatRoutingRules.Queue(3, claimed: false, reopened: true, product));
        Assert.Null(ChatRoutingRules.Queue(3, claimed: false, reopened: true, null));
    }

    [Fact]
    public async Task Customer_read_receipt_does_not_conflict_with_a_staff_claim()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        app.ActAs(s.Customer, "Customer");
        var m = await app.RunAsync(sp => Chat(sp).SendMineAsync(Send()));
        app.ActAs(1, "Admin");
        await using var staff = app.CreateScope();
        await staff.ServiceProvider.GetRequiredService<StoreDbContext>().Set<ChatConversation>().SingleAsync(x => x.Id == m.ConversationId);
        app.ActAs(s.Customer, "Customer");
        await app.RunAsync(sp => Chat(sp).ReadAsync(m.ConversationId, m.Id));
        app.ActAs(1, "Admin");
        await Chat(staff.ServiceProvider).ClaimAsync(m.ConversationId);
        app.ActAs(s.Customer, "Customer");
        Assert.Equal(m.Id, (await app.RunAsync(sp => Chat(sp).MineAsync()))!.CustomerReadMessageId);
    }

    [Fact]
    public async Task Closing_a_staff_account_keeps_its_replies_for_the_customer()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        app.ActAs(s.Customer, "Customer");
        var m = await app.RunAsync(sp => Chat(sp).SendMineAsync(Send()));
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Chat(sp).GrantAsync(new() { UserId = s.Agent }));
        app.ActAs(s.Agent, "Customer");
        await app.RunAsync(sp => Chat(sp).ClaimAsync(m.ConversationId));
        await app.RunAsync(sp => Chat(sp).SendStaffAsync(m.ConversationId, Send("Brand answer")));
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IAccountStatusService>().CloseAccountAsync(s.Agent));
        app.ActAs(s.Customer, "Customer");
        var reply = (await app.RunAsync(sp => Chat(sp).MessagesAsync(m.ConversationId))).Items.Single(x => x.Kind == ChatSenderKind.Staff);
        Assert.Equal("Brand answer", reply.Text);
        Assert.Null(reply.SenderUserId);
        var mine = (await app.RunAsync(sp => Chat(sp).MineAsync()))!;
        Assert.Null(mine.AssignedUserId);
        Assert.Equal(ChatStatus.Pending, mine.Status);
    }

    [Fact]
    public async Task Reports_hide_messages_and_private_files_without_leaking_other_conversations()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        app.ActAs(s.Customer, "Customer");
        var dto = Send("reported text"); dto.Files = [Image()];
        var m = await app.RunAsync(sp => Chat(sp).SendMineAsync(dto));
        app.ActAs(s.Other, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => sp.GetRequiredService<IReportService>().CreateAsync(new()
            { TargetId = m.Id, TargetType = ReportTargetType.ChatMessage, Data = "report" })));
        app.ActAs(1, "Admin");
        var report = await app.RunAsync(sp => sp.GetRequiredService<IReportService>().CreateAsync(new()
            { TargetId = m.Id, TargetType = ReportTargetType.ChatMessage, Data = "abuse" }));
        await app.RunAsync(sp => sp.GetRequiredService<IReportService>().AcceptAsync(report, "Confirmed"));
        app.ActAs(s.Customer, "Customer");
        Assert.True(Assert.Single((await app.RunAsync(sp => Chat(sp).MessagesAsync(m.ConversationId))).Items).Unavailable);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Chat(sp).DownloadAsync(m.Attachments[0].Id)));
    }

    [Fact]
    public async Task Account_closure_erases_chat_in_the_same_transaction_and_queues_private_cleanup()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        app.ActAs(s.Customer, "Customer");
        var dto = Send("personal data"); dto.Files = [Image()];
        var m = await app.RunAsync(sp => Chat(sp).SendMineAsync(dto));
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IAccountStatusService>().CloseAccountAsync(s.Customer));
        await using (var db = app.CreateDbContext())
        {
            var conversation = await db.Set<ChatConversation>().SingleAsync();
            Assert.Null(conversation.CustomerUserId);
            var erased = await db.Set<ChatMessage>().SingleAsync();
            Assert.Equal("", erased.Text); Assert.Null(erased.SenderUserId); Assert.NotNull(erased.ErasedAt);
            Assert.True((await db.Set<ChatAttachment>().SingleAsync()).DeletePending);
        }
        Assert.Single(app.Documents.Stored); // closure does not call external storage inside its transaction
        await app.RunAsync(sp => sp.GetRequiredService<ChatPrivacy>().ProcessAsync());
        Assert.Empty(app.Documents.Stored);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Chat(sp).GetAsync(m.ConversationId)));
    }

    [Fact]
    public async Task Retention_erases_old_content_and_still_cleans_files_with_chat_disabled()
    {
        await using var app = new AppHarness();
        var s = await SetupAsync(app);
        app.ActAs(s.Customer, "Customer");
        var dto = Send(); dto.Files = [Image()];
        await app.RunAsync(sp => Chat(sp).SendMineAsync(dto));
        await using (var db = app.CreateDbContext())
            await db.Set<ChatMessage>().ExecuteUpdateAsync(x => x.SetProperty(m => m.CreatedAt, DateTime.UtcNow.AddMonths(-25)));
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.ChatEnabled, 0, "Disable module"));
        Assert.Equal(1, await app.RunAsync(sp => sp.GetRequiredService<ChatPrivacy>().ProcessAsync()));
        Assert.Empty(app.Documents.Stored);
        Assert.Equal(0, await app.RunAsync(sp => sp.GetRequiredService<ChatPrivacy>().ProcessAsync()));
    }

    [Fact]
    public async Task Http_authorization_multipart_and_rate_limit_use_real_pipeline()
    {
        await using var app = await AppHarness.StartHttpAsync();
        var s = await SetupAsync(app);
        await using (var db = app.CreateDbContext()) await SetAsync(db, BusinessSettingKeys.ChatMessagesPerMinute, 1);
        app.CurrentUser.Anonymous = true;
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Http.GetAsync("api/chat/me")).StatusCode);
        app.ActAs(s.Customer, "Customer");
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.GetAsync("api/admin/chat/grants")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.GetAsync("api/chat/staff/queue")).StatusCode);
        using var form = new MultipartFormDataContent { { new StringContent(Guid.NewGuid().ToString()), "ClientKey" }, { new StringContent("hello"), "Text" } };
        var sent = await app.Http.PostAsync("api/chat/me/messages", form);
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        using var second = new MultipartFormDataContent { { new StringContent(Guid.NewGuid().ToString()), "ClientKey" }, { new StringContent("again"), "Text" } };
        Assert.Equal(HttpStatusCode.TooManyRequests, (await app.Http.PostAsync("api/chat/me/messages", second)).StatusCode);
        Assert.Empty(app.ServerErrors.Errors);
    }
}
