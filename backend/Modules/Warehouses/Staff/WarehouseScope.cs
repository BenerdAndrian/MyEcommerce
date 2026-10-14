// Phạm vi kho (D2, quy tắc tách bạch user duyệt 2026-10-15):
// - View: Admin xem mọi kho; Warehouse xem các kho được phân công.
// - Operate (vận hành kho: shipment/parcel, đóng gói, rate, label, vận đơn trả/đổi/gửi trả, nhận hàng, kiểm định):
//   CHỈ role Warehouse + được phân công kho đó (UserWarehouses). Có role Admin không tự có quyền vận hành;
//   Admin + Warehouse cũng chỉ vận hành ở kho được phân công. Admin không tự được gán mọi kho.
// Role đọc từ token (nhiều role/tài khoản); phân công đọc DB mỗi request (đổi là có hiệu lực ngay).
// Kiểm tra theo kho của TÀI NGUYÊN (shipment, after-sale), không tin warehouseId/shipmentId client gửi.
public enum WarehouseAccess
{
    View,
    Operate
}

public interface IWarehouseScope
{
    // Kho được vận hành (rỗng nếu không có role Warehouse)
    Task<IReadOnlySet<int>> OperableWarehouseIdsAsync(CancellationToken cancellationToken = default);

    // Kho được xem; null = mọi kho (Admin)
    Task<IReadOnlySet<int>?> ViewableWarehouseIdsAsync(CancellationToken cancellationToken = default);

    Task<bool> CanAsync(int warehouseId, WarehouseAccess access, CancellationToken cancellationToken = default);

    // 403 nếu không có quyền trên kho này
    Task EnsureAsync(int warehouseId, WarehouseAccess access, CancellationToken cancellationToken = default);

    // 403 nếu không có quyền trên kho nào trong danh sách
    Task EnsureAnyAsync(IEnumerable<int> warehouseIds, WarehouseAccess access, CancellationToken cancellationToken = default);

    // Kho của after-sale = kho nhận hàng trả (OptedWarehouseId); chưa chọn thì một trong các kho của đơn
    Task<bool> CanAccessAfterSaleAsync(AfterSales afterSale, WarehouseAccess access, CancellationToken cancellationToken = default);

    Task EnsureAfterSaleAsync(AfterSales afterSale, WarehouseAccess access, CancellationToken cancellationToken = default);
}

public class WarehouseScope : IWarehouseScope
{
    public const string AdminRole = "Admin";
    public const string WarehouseRole = "Warehouse";

    private readonly ICurrentUserService _currentUserService;
    private readonly IBaseRepository<UserWarehouse> _assignments;
    private readonly IBaseRepository<OrderWarehouse> _orderWarehouses;

    // Tính 1 lần cho mỗi request (scoped)
    private IReadOnlySet<int>? _operable;

    public WarehouseScope(
        ICurrentUserService currentUserService,
        IBaseRepository<UserWarehouse> assignments,
        IBaseRepository<OrderWarehouse> orderWarehouses)
    {
        _currentUserService = currentUserService;
        _assignments = assignments;
        _orderWarehouses = orderWarehouses;
    }

    public async Task<IReadOnlySet<int>> OperableWarehouseIdsAsync(CancellationToken cancellationToken = default)
    {
        if (_operable != null)
            return _operable;

        if (!_currentUserService.IsInRole(WarehouseRole))
        {
            _operable = new HashSet<int>();
            return _operable;
        }

        var userId = _currentUserService.UserId;
        var rows = await _assignments.GetAllAsync(q => q.Where(x => x.UserId == userId));
        _operable = rows.Select(x => x.WarehouseId).ToHashSet();
        return _operable;
    }

    public async Task<IReadOnlySet<int>?> ViewableWarehouseIdsAsync(CancellationToken cancellationToken = default)
    {
        if (_currentUserService.IsInRole(AdminRole))
            return null;

        return await OperableWarehouseIdsAsync(cancellationToken);
    }

    public async Task<bool> CanAsync(int warehouseId, WarehouseAccess access, CancellationToken cancellationToken = default)
    {
        var allowed = access == WarehouseAccess.View
            ? await ViewableWarehouseIdsAsync(cancellationToken)
            : await OperableWarehouseIdsAsync(cancellationToken);

        return allowed == null || allowed.Contains(warehouseId);
    }

    public async Task EnsureAsync(int warehouseId, WarehouseAccess access, CancellationToken cancellationToken = default)
    {
        if (!await CanAsync(warehouseId, access, cancellationToken))
            throw Denied(access);
    }

    public async Task EnsureAnyAsync(IEnumerable<int> warehouseIds, WarehouseAccess access, CancellationToken cancellationToken = default)
    {
        foreach (var warehouseId in warehouseIds.Distinct())
        {
            if (await CanAsync(warehouseId, access, cancellationToken))
                return;
        }

        // Admin xem được cả khi đơn chưa gắn kho nào
        if (access == WarehouseAccess.View && await ViewableWarehouseIdsAsync(cancellationToken) == null)
            return;

        throw Denied(access);
    }

    public async Task<bool> CanAccessAfterSaleAsync(AfterSales afterSale, WarehouseAccess access, CancellationToken cancellationToken = default)
    {
        if (afterSale.OptedWarehouseId is { } receivingWarehouseId)
            return await CanAsync(receivingWarehouseId, access, cancellationToken);

        if (access == WarehouseAccess.View && await ViewableWarehouseIdsAsync(cancellationToken) == null)
            return true;

        var allowed = access == WarehouseAccess.View
            ? (await ViewableWarehouseIdsAsync(cancellationToken))!
            : await OperableWarehouseIdsAsync(cancellationToken);

        if (allowed.Count == 0)
            return false;

        var orderWarehouseIds = (await _orderWarehouses.GetAllAsync(q => q.Where(x => x.OrderId == afterSale.OrderId)))
            .Select(x => x.WarehouseId);

        return orderWarehouseIds.Any(allowed.Contains);
    }

    public async Task EnsureAfterSaleAsync(AfterSales afterSale, WarehouseAccess access, CancellationToken cancellationToken = default)
    {
        if (!await CanAccessAfterSaleAsync(afterSale, access, cancellationToken))
            throw Denied(access);
    }

    private static ForbiddenException Denied(WarehouseAccess access) =>
        access == WarehouseAccess.Operate
            ? new ForbiddenException("Thao tác vận hành kho cần vai trò Warehouse và được phân công vào kho này.")
            : new ForbiddenException("Bạn không phụ trách kho này.");
}
