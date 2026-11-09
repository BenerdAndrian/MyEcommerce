// Realtime (design/realtime.md RT3–RT6, RT10; user duyệt 2026-10-31): gợi ý "màn hình X cần tải lại" — KHÔNG chứa dữ liệu,
// màn hình tải lại qua REST (REST là sự thật). Lõi gọi IStoreScreens ở bất kỳ đâu (kể cả trong transaction: chỉ gửi sau commit).
// Mặc định NoStoreScreenPush (gói không dùng realtime); module Realtime thay bằng SignalR.
public static class StoreScreenTopics
{
    public const string Pos = "pos";        // quầy: yêu cầu chuyển khoản, đơn chờ / hóa đơn mở
    public const string Floor = "floor";    // sơ đồ bàn, yêu cầu gọi món QR, đặt bàn, món ra
    public const string Pickup = "pickup";  // quầy nhận hàng
    public const string Menu = "menu";      // tạm hết món, số phần

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Pos, Floor, Pickup, Menu };
}

public interface IStoreScreenPush
{
    // Nhân viên: nhóm (cửa hàng, chủ đề)
    Task ChangedAsync(int storeId, string topic, string entity, IReadOnlyCollection<int> ids, CancellationToken ct = default);
    // R2 khách QR (ẩn danh): bàn của khách / mọi khách đang mở thực đơn của cửa hàng — chỉ tên thực thể, không id
    Task GuestTableChangedAsync(int tableId, string entity, CancellationToken ct = default);
    Task GuestStoreChangedAsync(int storeId, string entity, CancellationToken ct = default);
    // R3 khách đã đăng nhập (RT7): qua NotificationHub có sẵn, sự kiện "changed" { entity, id } tới chính khách
    Task ShopperChangedAsync(int userId, string entity, int id, CancellationToken ct = default);
    // 2026-11-05 nhân viên (kho + Admin) của màn kho: cùng sự kiện "changed" { entity, id } trên NotificationHub, gửi cho nhiều người
    Task UsersChangedAsync(IReadOnlyCollection<int> userIds, string entity, int id, CancellationToken ct = default);
    // DV4 (2026-11-01): màn hình phía khách của quầy — gửi trạng thái giỏ (có dữ liệu: chính là thứ khách nhìn thấy), null = xóa
    Task RegisterDisplayAsync(int registerId, PosDisplayStateDto? state, CancellationToken ct = default);
}

// Ai được vào nhóm màn hình của một cửa hàng (module Stores cài theo phân công; mặc định không ai — gói không có cửa hàng)
public interface IStoreScreenAccess
{
    Task<bool> CanJoinAsync(int storeId, string topic, CancellationToken ct = default);
}

public sealed class NoStoreScreenAccess : IStoreScreenAccess
{
    public Task<bool> CanJoinAsync(int storeId, string topic, CancellationToken ct = default) => Task.FromResult(false);
}

public sealed class NoStoreScreenPush : IStoreScreenPush
{
    public Task RegisterDisplayAsync(int registerId, PosDisplayStateDto? state, CancellationToken ct = default) => Task.CompletedTask;
    public Task ChangedAsync(int storeId, string topic, string entity, IReadOnlyCollection<int> ids, CancellationToken ct = default) => Task.CompletedTask;
    public Task GuestTableChangedAsync(int tableId, string entity, CancellationToken ct = default) => Task.CompletedTask;
    public Task GuestStoreChangedAsync(int storeId, string entity, CancellationToken ct = default) => Task.CompletedTask;
    public Task ShopperChangedAsync(int userId, string entity, int id, CancellationToken ct = default) => Task.CompletedTask;
    public Task UsersChangedAsync(IReadOnlyCollection<int> userIds, string entity, int id, CancellationToken ct = default) => Task.CompletedTask;
}

// R2: đơn nào đang là hóa đơn của bàn nào (module DineIn cài; mặc định không có bàn) — để bếp / quầy chỉ cần biết đơn
public interface IOrderTableLookup
{
    Task<IReadOnlyDictionary<int, int>> TablesAsync(IReadOnlyCollection<int> orderIds, CancellationToken ct = default);
}

public sealed class NoOrderTables : IOrderTableLookup
{
    public Task<IReadOnlyDictionary<int, int>> TablesAsync(IReadOnlyCollection<int> orderIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>());
}

// R2 RT6: mã QR bàn → (bàn, cửa hàng) nếu bàn còn hoạt động (module DineIn cài)
public interface IGuestTableTokens
{
    Task<(int TableId, int StoreId)?> ResolveAsync(string token, CancellationToken ct = default);
}

public sealed class NoGuestTables : IGuestTableTokens
{
    public Task<(int TableId, int StoreId)?> ResolveAsync(string token, CancellationToken ct = default) => Task.FromResult<(int, int)?>(null);
}

// DV4 (2026-11-01): khóa máy của màn hình phía khách → quầy + trạng thái hiện tại (module POS cài; tắt → không có màn hình)
public interface IPosDisplayDevices
{
    Task<PosDisplayJoin?> ResolveAsync(string key, CancellationToken ct = default);
}

public sealed record PosDisplayJoin(int RegisterId, int StoreId, PosDisplayStateDto? Current);

public sealed class NoPosDisplayDevices : IPosDisplayDevices
{
    public Task<PosDisplayJoin?> ResolveAsync(string key, CancellationToken ct = default) => Task.FromResult<PosDisplayJoin?>(null);
}

// Trạng thái màn hình khách do máy POS gửi (giá tính ở POS / server, màn hình chỉ hiển thị)
public class PosDisplayStateDto
{
    public List<PosDisplayLineDto> Lines { get; set; } = [];
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
    public string Currency { get; set; } = "VND";
    // Chuỗi QR chuyển khoản (nếu đang chờ chuyển khoản) + lời nhắn ("Cảm ơn quý khách")
    public string? TransferQr { get; set; }
    public string? Message { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class PosDisplayLineDto
{
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
}

// Điểm gọi duy nhất của nghiệp vụ: gửi sau commit, lỗi chỉ log
public interface IStoreScreens
{
    Task ChangedAsync(int storeId, string topic, string entity, params int[] ids);
    Task GuestTableChangedAsync(int tableId, string entity);
    Task GuestStoreChangedAsync(int storeId, string entity);
    Task ShopperChangedAsync(int userId, string entity, int id);
    Task UsersChangedAsync(IReadOnlyCollection<int> userIds, string entity, int id);
    // Đơn đổi (món ra, thanh toán…): sơ đồ bàn + khách của bàn đang dùng đơn đó
    Task OrdersChangedAsync(int storeId, string entity, IReadOnlyCollection<int> orderIds);
}

public sealed class StoreScreens(IAfterCommit afterCommit, IStoreScreenPush push, IOrderTableLookup tables) : IStoreScreens
{
    public Task ChangedAsync(int storeId, string topic, string entity, params int[] ids) =>
        afterCommit.RunAsync(ct => push.ChangedAsync(storeId, topic, entity, ids, ct));

    public Task GuestTableChangedAsync(int tableId, string entity) =>
        afterCommit.RunAsync(ct => push.GuestTableChangedAsync(tableId, entity, ct));

    public Task GuestStoreChangedAsync(int storeId, string entity) =>
        afterCommit.RunAsync(ct => push.GuestStoreChangedAsync(storeId, entity, ct));

    public Task ShopperChangedAsync(int userId, string entity, int id) =>
        afterCommit.RunAsync(ct => push.ShopperChangedAsync(userId, entity, id, ct));

    public Task UsersChangedAsync(IReadOnlyCollection<int> userIds, string entity, int id) =>
        userIds.Count == 0 ? Task.CompletedTask : afterCommit.RunAsync(ct => push.UsersChangedAsync(userIds, entity, id, ct));

    // Tra bàn NGAY (cùng transaction / dữ liệu đang ghi); chỉ việc gửi đợi sau commit — callback sau commit không truy vấn DB
    public async Task OrdersChangedAsync(int storeId, string entity, IReadOnlyCollection<int> orderIds)
    {
        if (orderIds.Count == 0)
            return;
        var byTable = await tables.TablesAsync(orderIds);
        if (byTable.Count == 0)
            return;
        await afterCommit.RunAsync(async ct =>
        {
            await push.ChangedAsync(storeId, StoreScreenTopics.Floor, entity, byTable.Keys.ToList(), ct);
            foreach (var tableId in byTable.Values.Distinct())
                await push.GuestTableChangedAsync(tableId, entity, ct);
        });
    }
}
