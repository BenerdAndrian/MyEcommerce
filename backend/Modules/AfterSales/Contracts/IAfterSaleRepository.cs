
using es;

public interface IAfterSalesRepository : IBaseRepository<AfterSales>
{
    // Order item đang có yêu cầu after-sale chưa xử lý xong (chờ duyệt, hoặc đã duyệt chờ kiểm định)
    Task<HashSet<int>> GetOpenAfterSaleOrderItemIdsAsync(int orderId);

    // Request đã duyệt, chờ hàng trả, quá hạn bàn giao, chưa đánh dấu (tracked, cho worker)
    Task<List<AfterSales>> GetAwaitingReturnPastHandoverAsync(DateTime now, int take, CancellationToken cancellationToken);

    // warehouseIds != null: chỉ yêu cầu thuộc các kho này (kho nhận hàng trả, chưa chọn thì kho của đơn)
    Task<PagedResult<AfterSales>> QueryAfterSalesAsync(
        AfterSalesQueryDto request,
        CancellationToken cancellationToken,
        IReadOnlyCollection<int>? warehouseIds = null);

    Task<PagedResult<AfterSales>> QueryByUserIdAsync(
        int userId,
        AfterSalesQueryDto request,
        CancellationToken cancellationToken);

    Task<AfterSales?> GetByIdAsync(
        int afterSalesId,
        CancellationToken cancellationToken);

    Task<AfterSales?> GetByIdAsync(int afterSalesId);

    Task<AfterSales?> GetByIdForUserAsync(
        int afterSalesId,
        int userId,
        CancellationToken cancellationToken);

    Task<AfterSales> AddAsync(
        AfterSales entity,
        CancellationToken cancellationToken);

    Task<int> GetTotalAfterSalesQuantityByOrderItemIdAsync(
        int orderItemId,
        CancellationToken cancellationToken);

    Task<string?> GetOrderCurrencyAsync(int orderId);

    // Trong transaction của caller: khóa ghi dòng after-sale tới commit/rollback → các thao tác tranh chấp cùng yêu cầu xếp hàng
    Task LockForUpdateAsync(int afterSaleId, CancellationToken cancellationToken);
    Task<int> GetInspectedUnitsBeforeAsync(int orderItemId, int afterSaleId);
}
