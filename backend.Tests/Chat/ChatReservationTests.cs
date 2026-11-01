using backend.Tests.Infrastructure;
using backend.Tests.Stores;
using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Chat;

// CH5 b: the conversation handler books a table for the customer through the dine-in service.
public class ChatReservationTests
{
    private static ChatService Chat(IServiceProvider sp) => sp.GetRequiredService<ChatService>();
    private static ChatReservations Booking(IServiceProvider sp) => sp.GetRequiredService<ChatReservations>();

    [Fact]
    public async Task Handler_books_for_the_customer_once_and_the_customer_owns_it()
    {
        await using var app = new AppHarness();
        var (_, cashier, manager) = await PosPromotionTests.CounterAsync(app);
        app.ActAs(1, "Admin");
        int store;
        await using (var db = app.CreateDbContext())
        {
            await ChatWorkflowTests.SetAsync(db, BusinessSettingKeys.ChatEnabled, 1);
            store = await db.Set<Store>().Where(x => x.Code == "HN").Select(x => x.Id).SingleAsync();
            await db.Users.Where(x => x.Id == 3).ExecuteUpdateAsync(u => u.SetProperty(x => x.PhoneNumber, "0901234567")
                .SetProperty(x => x.FullName, "Khách Chat"));
        }
        var dining = (IServiceProvider sp) => sp.GetRequiredService<IDineInService>();
        var area = await app.RunAsync(sp => dining(sp).CreateAreaAsync(store, new DiningAreaUpsertDto { Name = "Chat" }));
        await app.RunAsync(sp => dining(sp).CreateTableAsync(store, new DiningTableUpsertDto { AreaId = area.AreaId, Name = "C1", Seats = 4 }));
        await app.RunAsync(sp => Chat(sp).GrantAsync(new() { UserId = manager, StoreId = store }));
        await app.RunAsync(sp => Chat(sp).GrantAsync(new() { UserId = cashier, StoreId = store }));

        app.ActAs(3, "Customer");
        var question = await app.RunAsync(sp => Chat(sp).SendMineAsync(new() { ClientKey = Guid.NewGuid(), Text = "Tối mai còn bàn 2 người?",
            ContextKind = ChatContextKind.Store, ContextId = store }));
        var cid = question.ConversationId;
        var dto = new ChatBookTableDto { IdempotencyKey = "chat-book-1", Guests = 2, StartsAt = DateTime.UtcNow.AddDays(1) };

        // Not the handler (granted cashier, nobody claimed yet / claimed by someone else): refused, nothing created.
        app.ActAs(cashier, "Customer", "Cashier");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Booking(sp).BookAsync(cid, dto)));
        app.ActAs(manager, "Customer", "StoreManager");
        await app.RunAsync(sp => Chat(sp).ClaimAsync(cid));
        app.ActAs(cashier, "Customer", "Cashier");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Booking(sp).BookAsync(cid, dto)));
        await using (var db = app.CreateDbContext())
            Assert.False(await db.Set<DineInReservation>().AnyAsync());

        app.ActAs(manager, "Customer", "StoreManager");
        var booked = await app.RunAsync(sp => Booking(sp).BookAsync(cid, dto));
        Assert.Equal(3, booked.Reservation.CustomerUserId);
        Assert.Equal("Khách Chat", booked.Reservation.GuestName);
        Assert.Equal("0901234567", booked.Reservation.Phone);
        Assert.Equal(store, booked.Reservation.StoreId);
        Assert.Equal(ChatSenderKind.Staff, booked.Message.Kind);
        Assert.Equal(ChatContextKind.Reservation, booked.Message.ContextKind);
        Assert.Equal(booked.Reservation.ReservationId, booked.Message.ContextId);

        // Retry (lost response): same reservation, same message, nothing duplicated.
        var again = await app.RunAsync(sp => Booking(sp).BookAsync(cid, dto));
        Assert.Equal(booked.Reservation.ReservationId, again.Reservation.ReservationId);
        Assert.Equal(booked.Message.Id, again.Message.Id);
        await using (var db = app.CreateDbContext())
        {
            Assert.Equal(1, await db.Set<DineInReservation>().CountAsync());
            Assert.Equal(1, await db.Set<ChatMessage>().CountAsync(x => x.ContextKind == ChatContextKind.Reservation));
        }

        // The customer owns it: listed under "mine" and openable from the chat context.
        app.ActAs(3, "Customer");
        var mine = await app.RunAsync(sp => sp.GetRequiredService<IDineInReservationService>()
            .ListAsync(null, DateTime.UtcNow, DateTime.UtcNow.AddDays(2), true));
        Assert.Contains(mine, x => x.ReservationId == booked.Reservation.ReservationId);
        var page = await app.RunAsync(sp => Chat(sp).MessagesAsync(cid));
        Assert.Contains(page.Items, x => x.ContextKind == ChatContextKind.Reservation && x.ContextId == booked.Reservation.ReservationId);
    }
}
