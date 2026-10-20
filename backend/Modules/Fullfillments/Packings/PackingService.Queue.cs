namespace Ecommerce.Application.Services;

// Hàng đợi đơn của kho (s15): nhân viên kho tìm việc cần làm mà không phải biết trước orderId.
// Phạm vi: Admin xem mọi kho; Warehouse chỉ kho được phân công (IWarehouseScope.View).
public partial class PackingService
{
    public async Task<PagedResult<WarehouseOrderQueueItemDto>> GetWarehouseOrdersAsync(
        WarehouseOrderQueryDto request,
        CancellationToken cancellationToken)
    {
        var viewable = await _warehouseScope.ViewableWarehouseIdsAsync(cancellationToken);

        // Lọc kho ngoài phạm vi → 403 rõ ràng thay vì danh sách rỗng khó hiểu
        if (request.WarehouseId != null)
            await _warehouseScope.EnsureAsync(request.WarehouseId.Value, WarehouseAccess.View, cancellationToken);

        return await _packingRepository.QueryWarehouseOrdersAsync(request, viewable, cancellationToken);
    }
}
