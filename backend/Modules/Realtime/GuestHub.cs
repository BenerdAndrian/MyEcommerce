using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

// R2 RT6: khách quét QR tại bàn (không đăng nhập) kết nối /hubs/guest, gọi JoinTable(token) → nhận "changed" { entity }
// (yêu cầu được nhận / món ra / hóa đơn / thực đơn) rồi tải lại qua API khách. Không có dữ liệu, không id.
// ⚙️ Giới hạn số kết nối đồng thời / IP (Realtime:GuestMaxConnectionsPerIp, mặc định 20) chống mở hàng loạt kết nối.
[AllowAnonymous]
public sealed class GuestHub(IGuestTableTokens tables, IConfiguration configuration) : Hub
{
    public const string Path = "/hubs/guest";
    public const string ClientMethod = "changed";
    private static readonly ConcurrentDictionary<string, int> ConnectionsPerIp = new();

    public static string TableGroup(int tableId) => $"guest-table-{tableId}";
    public static string StoreGroup(int storeId) => $"guest-store-{storeId}";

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
}
