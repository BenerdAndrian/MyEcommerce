// Realtime (design/realtime.md RT3–RT5, RT10; user duyệt 2026-10-31): gợi ý "màn hình X của cửa hàng Y cần tải lại" — KHÔNG chứa dữ liệu,
// màn hình tải lại qua REST (REST là sự thật). Lõi gọi IStoreScreens ở bất kỳ đâu (kể cả trong transaction: chỉ gửi sau commit).
// Mặc định NoStoreScreenPush (gói không dùng realtime); module Realtime thay bằng SignalR.
public static class StoreScreenTopics
{
    public const string Pos = "pos";        // quầy: yêu cầu chuyển khoản, đơn chờ / hóa đơn mở
    public const string Floor = "floor";    // sơ đồ bàn, yêu cầu gọi món QR, đặt bàn
    public const string Pickup = "pickup";  // quầy nhận hàng
    public const string Menu = "menu";      // tạm hết món, số phần

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Pos, Floor, Pickup, Menu };
}

public interface IStoreScreenPush
{
    Task ChangedAsync(int storeId, string topic, string entity, IReadOnlyCollection<int> ids, CancellationToken ct = default);
}

public sealed class NoStoreScreenPush : IStoreScreenPush
{
    public Task ChangedAsync(int storeId, string topic, string entity, IReadOnlyCollection<int> ids, CancellationToken ct = default) => Task.CompletedTask;
}

// Điểm gọi duy nhất của nghiệp vụ: gửi sau commit, lỗi chỉ log
public interface IStoreScreens
{
    Task ChangedAsync(int storeId, string topic, string entity, params int[] ids);
}

public sealed class StoreScreens(IAfterCommit afterCommit, IStoreScreenPush push) : IStoreScreens
{
    public Task ChangedAsync(int storeId, string topic, string entity, params int[] ids) =>
        afterCommit.RunAsync(ct => push.ChangedAsync(storeId, topic, entity, ids, ct));
}
