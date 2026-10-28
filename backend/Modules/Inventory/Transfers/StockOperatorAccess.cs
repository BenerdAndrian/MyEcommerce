// s15v (điều chuyển + bổ sung hàng): ai thao tác tồn của một kho. Điểm mở rộng: lõi = nhân viên kho được phân công (role
// Warehouse); module cửa hàng (tùy chọn) thêm StoreManager của cửa hàng bán từ kho đó (T1). Kho dùng hỏi "có ai cho phép không"
// thay vì biết vai trò của module khác.
public interface IStockOperatorAccess
{
    // Người đang đăng nhập được đề xuất / xuất / nhận / đặt ngưỡng cho kho này?
    Task<bool> CanOperateAsync(int warehouseId, CancellationToken ct = default);
    // Kho người đang đăng nhập thao tác được (để lọc danh sách)
    Task<IReadOnlySet<int>> OperableWarehouseIdsAsync(CancellationToken ct = default);
    // Người nhận thông báo cho các kho này
    Task<List<int>> OperatorUserIdsAsync(IReadOnlyCollection<int> warehouseIds, CancellationToken ct = default);
}

public sealed class WarehouseStaffStockAccess(IWarehouseScope scope, INotificationRecipients recipients) : IStockOperatorAccess
{
    public Task<bool> CanOperateAsync(int warehouseId, CancellationToken ct = default) => scope.CanAsync(warehouseId, WarehouseAccess.Operate, ct);
    public Task<IReadOnlySet<int>> OperableWarehouseIdsAsync(CancellationToken ct = default) => scope.OperableWarehouseIdsAsync(ct);
    public Task<List<int>> OperatorUserIdsAsync(IReadOnlyCollection<int> warehouseIds, CancellationToken ct = default) => recipients.WarehouseStaffAsync(warehouseIds, ct);
}

// Gộp mọi nguồn quyền (một chỗ cho điều chuyển / bổ sung hàng / ngưỡng tồn)
public interface IStockOperators
{
    Task<bool> CanOperateAsync(int warehouseId, CancellationToken ct = default);
    Task EnsureCanOperateAsync(int warehouseId, CancellationToken ct = default);
    Task<IReadOnlySet<int>> OperableWarehouseIdsAsync(CancellationToken ct = default);
    Task<List<int>> UserIdsAsync(IReadOnlyCollection<int> warehouseIds, CancellationToken ct = default);
}

public sealed class StockOperators(IEnumerable<IStockOperatorAccess> sources) : IStockOperators
{
    public async Task<bool> CanOperateAsync(int warehouseId, CancellationToken ct = default)
    {
        foreach (var source in sources)
            if (await source.CanOperateAsync(warehouseId, ct))
                return true;
        return false;
    }

    public async Task EnsureCanOperateAsync(int warehouseId, CancellationToken ct = default)
    {
        if (!await CanOperateAsync(warehouseId, ct))
            throw new ForbiddenException("Bạn không phụ trách kho này.");
    }

    public async Task<IReadOnlySet<int>> OperableWarehouseIdsAsync(CancellationToken ct = default)
    {
        var all = new HashSet<int>();
        foreach (var source in sources)
            all.UnionWith(await source.OperableWarehouseIdsAsync(ct));
        return all;
    }

    public async Task<List<int>> UserIdsAsync(IReadOnlyCollection<int> warehouseIds, CancellationToken ct = default)
    {
        var all = new HashSet<int>();
        foreach (var source in sources)
            all.UnionWith(await source.OperatorUserIdsAsync(warehouseIds, ct));
        return all.ToList();
    }
}
