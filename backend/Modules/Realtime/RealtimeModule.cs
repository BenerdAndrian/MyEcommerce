using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection.Extensions;

// Module tùy chọn "Realtime" (design/realtime.md, user duyệt 2026-10-31): màn hình cửa hàng kết nối /hubs/store (JWT qua header hoặc
// ?access_token=), gọi Join(storeId, topic) rồi nghe "changed" { storeId, topic, entity, ids } → debounce, tải lại REST; kết nối lại → tải lại hết.
// Tắt module → lõi dùng NoStoreScreenPush (không đẩy gì; màn hình vẫn tải lại theo REST / poll).
[Authorize]
public sealed class StoreHub(IStoreScope scope, ICurrentUserService currentUser) : Hub
{
    public const string Path = "/hubs/store";
    public const string ClientMethod = "changed";

    public static string Group(int storeId, string topic) => $"store-{storeId}-{topic}";

    // RT8: kiểm quyền khi vào nhóm (theo chủ đề); gợi ý không chứa dữ liệu nên giữ tới khi ngắt kết nối
    public static StoreAccess? AccessFor(string topic) => topic switch
    {
        StoreScreenTopics.Pos or StoreScreenTopics.Menu or StoreScreenTopics.Pickup => StoreAccess.Sell,
        StoreScreenTopics.Floor => StoreAccess.Serve,
        _ => null
    };

    public async Task Join(int storeId, string topic)
    {
        var access = AccessFor(topic) ?? throw new HubException("Chủ đề không hợp lệ.");
        if (!currentUser.IsInRole("Admin") && !await scope.CanAsync(storeId, access))
            throw new HubException("Bạn chưa được phân công ở cửa hàng này.");
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(storeId, topic));
    }

    public Task Leave(int storeId, string topic) => Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(storeId, topic));
}

public sealed class SignalRStoreScreenPush(IHubContext<StoreHub> hub, IHubContext<GuestHub> guests, IHubContext<NotificationHub> shoppers) : IStoreScreenPush
{
    public Task ChangedAsync(int storeId, string topic, string entity, IReadOnlyCollection<int> ids, CancellationToken ct = default) =>
        hub.Clients.Group(StoreHub.Group(storeId, topic)).SendAsync(StoreHub.ClientMethod, new { storeId, topic, entity, ids }, ct);

    public Task GuestTableChangedAsync(int tableId, string entity, CancellationToken ct = default) =>
        guests.Clients.Group(GuestHub.TableGroup(tableId)).SendAsync(GuestHub.ClientMethod, new { entity }, ct);

    public Task GuestStoreChangedAsync(int storeId, string entity, CancellationToken ct = default) =>
        guests.Clients.Group(GuestHub.StoreGroup(storeId)).SendAsync(GuestHub.ClientMethod, new { entity }, ct);

    // R3: khách đã đăng nhập — cùng kết nối /hubs/notifications, sự kiện thứ hai "changed" (bên cạnh "notification")
    // DV4: màn hình khách của quầy (đã vào nhóm bằng khóa máy qua GuestHub.JoinDisplay)
    public Task RegisterDisplayAsync(int registerId, PosDisplayStateDto? state, CancellationToken ct = default) =>
        guests.Clients.Group(GuestHub.DisplayGroup(registerId)).SendAsync(GuestHub.DisplayMethod, state, ct);

    public Task ShopperChangedAsync(int userId, string entity, int id, CancellationToken ct = default) =>
        shoppers.Clients.User(userId.ToString(System.Globalization.CultureInfo.InvariantCulture)).SendAsync(NotificationHub.ChangedMethod, new { entity, id }, ct);

    public Task UsersChangedAsync(IReadOnlyCollection<int> userIds, string entity, int id, CancellationToken ct = default) =>
        shoppers.Clients.Users(userIds.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList())
            .SendAsync(NotificationHub.ChangedMethod, new { entity, id }, ct);
}

public static class RealtimeModule
{
    // Đăng ký SAU lõi: thay NoStoreScreenPush
    public static IServiceCollection AddRealtimeModule(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<IStoreScreenPush, SignalRStoreScreenPush>());
        return services;
    }
}
