using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

// R2 RT6: khách quét QR tại bàn (không đăng nhập) kết nối /hubs/guest, gọi JoinTable(token) → nhận "changed" { entity }
// (yêu cầu được nhận / món ra / hóa đơn / thực đơn) rồi tải lại qua API khách. Không có dữ liệu, không id.
// ⚙️ Giới hạn số kết nối đồng thời / IP (Realtime:GuestMaxConnectionsPerIp, mặc định 20) chống mở hàng loạt kết nối.
// DV4 (2026-11-01): màn hình phía khách cũng vào đây bằng khóa máy (JoinDisplay) → nhận "display" { lines, total… } của quầy.
[AllowAnonymous]
public sealed class GuestHub(IGuestTableTokens tables, IPosDisplayDevices displays, IConfiguration configuration) : Hub
{
    public const string Path = "/hubs/guest";
    public const string ClientMethod = "changed";
    private static readonly ConcurrentDictionary<string, int> ConnectionsPerIp = new();

    public static string TableGroup(int tableId) => $"guest-table-{tableId}";
    public static string StoreGroup(int storeId) => $"guest-store-{storeId}";
    public const string DisplayMethod = "display";
    public static string DisplayGroup(int registerId) => $"pos-display-{registerId}";

    private string Ip => Context.GetHttpContext()?.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    public override Task OnConnectedAsync()
    {
        var limit = Math.Max(1, configuration.GetValue("Realtime:GuestMaxConnectionsPerIp", 20));
        if (ConnectionsPerIp.AddOrUpdate(Ip, 1, (_, n) => n + 1) > limit)
            Context.Abort();   // OnDisconnected vẫn chạy → bộ đếm giảm lại
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        ConnectionsPerIp.AddOrUpdate(Ip, 0, (_, n) => Math.Max(0, n - 1));
        return base.OnDisconnectedAsync(exception);
    }

    public async Task JoinTable(string token)
    {
        var table = await tables.ResolveAsync(token) ?? throw new HubException("Mã bàn không hợp lệ.");
        await Groups.AddToGroupAsync(Context.ConnectionId, TableGroup(table.TableId));
        await Groups.AddToGroupAsync(Context.ConnectionId, StoreGroup(table.StoreId));
    }

    // Trả trạng thái hiện tại (màn hình mở / kết nối lại thấy ngay giỏ đang bán)
    public async Task<PosDisplayStateDto?> JoinDisplay(string deviceKey)
    {
        var display = await displays.ResolveAsync(deviceKey) ?? throw new HubException("Khóa thiết bị không hợp lệ.");
        await Groups.AddToGroupAsync(Context.ConnectionId, DisplayGroup(display.RegisterId));
        return display.Current;
    }
}
