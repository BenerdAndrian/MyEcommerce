
using ef;
using Microsoft.EntityFrameworkCore;

public class AfterSalesRepository
    : BaseRepository<AfterSales>, IAfterSalesRepository
{
    public AfterSalesRepository(StoreDbContext storeDbContext)
        : base(storeDbContext)
    {
    }

    // =========================================================
    // QUERY BASE
    // =========================================================

    private IQueryable<AfterSales> BuildQuery()
    {
        return _dbSet
            .AsNoTracking()
            .Include(x => x.User)
            .Include(x => x.Order)
            .Include(x => x.Item)
            .Include(x => x.ExchangeItem)
                .ThenInclude(x => x!.ProductVariant)
            .Include(x => x.AfterSalePickUpAddressSnapshot)
            .Include(x => x.AfterSaleDeliveryAddressSnapshot)
            .Include(x => x.Warehouse);
    }

    // =========================================================
    // GET ALL - ADMIN / WAREHOUSE
    // =========================================================

    public async Task<PagedResult<AfterSales>> QueryAfterSalesAsync(
        AfterSalesQueryDto request,
        CancellationToken cancellationToken,
        IReadOnlyCollection<int>? warehouseIds = null)
    {
        var query = BuildQuery();

        if (warehouseIds != null)
        {
            query = query.Where(x =>
                (x.OptedWarehouseId != null && warehouseIds.Contains(x.OptedWarehouseId.Value)) ||
                (x.OptedWarehouseId == null && x.Order.OrderWarehouses.Any(ow => warehouseIds.Contains(ow.WarehouseId))));
        }

        query = ApplyFilters(query, request);

        query = ApplySorting(query, request);

        return await query.ToPagedResultAsync(
            request.CurrentPage,
            request.PageSize);
    }

    // =========================================================
    // GET MY AFTER-SALES - CUSTOMER
    // =========================================================

    public async Task<PagedResult<AfterSales>> QueryByUserIdAsync(
        int userId,
        AfterSalesQueryDto request,
        CancellationToken cancellationToken)
    {
        var query = BuildQuery()
            .Where(x => x.UserId == userId);

        query = ApplyFilters(query, request);

        query = ApplySorting(query, request);

        return await query.ToPagedResultAsync(
            request.CurrentPage,
            request.PageSize);
    }

    // =========================================================
    // FILTER
    // =========================================================

    private static IQueryable<AfterSales> ApplyFilters(
        IQueryable<AfterSales> query,
        AfterSalesQueryDto request)
    {
        // Filter by type if supplied.
        // AfterSaleType should be nullable in the query DTO.
        if (request.AfterSaleType.HasValue)
        {
            query = query.Where(
                x => x.AfterSaleType == request.AfterSaleType.Value);
        }

        if (request.Statuses is { Count: > 0 })
        {
            var statuses = request.Statuses;
            query = query.Where(x => statuses.Contains(x.AfterSaleRequestStatus));
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();

            // Chữ: tìm trong ghi chú / ghi chú kiểm hàng. Số: thêm mã yêu cầu hoặc mã đơn (s15n: trước đây
            // phần số là Union của query với chính nó → không bao giờ tìm theo mã)
            if (int.TryParse(search, out var id))
            {
                query = query.Where(x =>
                    x.Id == id || x.OrderId == id ||
                    (x.Note != null && x.Note.Contains(search)) ||
                    (x.InspectionNote != null && x.InspectionNote.Contains(search)));
            }
            else
            {
                query = query.Where(x =>
                    (x.Note != null && x.Note.Contains(search)) ||
                    (x.InspectionNote != null && x.InspectionNote.Contains(search)));
            }
        }

        return query;
    }

    // =========================================================
    // SORT
    // =========================================================

    private static IQueryable<AfterSales> ApplySorting(
        IQueryable<AfterSales> query,
        AfterSalesQueryDto request)
    {
        var sortBy = request.SortBy?
            .Trim()
            .ToUpperInvariant();

        var descending = request.Descending;

        IOrderedQueryable<AfterSales> orderedQuery = sortBy switch
        {
            "ID" => descending
                ? query.OrderByDescending(x => x.Id)
                : query.OrderBy(x => x.Id),

            "ORDERID" => descending
                ? query.OrderByDescending(x => x.OrderId)
                : query.OrderBy(x => x.OrderId),

            "REQUESTEDAT" => descending
                ? query.OrderByDescending(x => x.RequestedAt)
                : query.OrderBy(x => x.RequestedAt),

            "INSPECTEDAT" => descending
                ? query.OrderByDescending(x => x.InspectedAt)
                : query.OrderBy(x => x.InspectedAt),

            "AFTERSALETYPE" => descending
                ? query.OrderByDescending(x => x.AfterSaleType)
                : query.OrderBy(x => x.AfterSaleType),

            "INSPECTIONSTATUS" => descending
                ? query.OrderByDescending(x => x.InspectionStatus)
                : query.OrderBy(x => x.InspectionStatus),

            "STATUS" or "AFTERSALEREQUESTSTATUS" => descending
                ? query.OrderByDescending(x => x.AfterSaleRequestStatus)
                : query.OrderBy(x => x.AfterSaleRequestStatus),

            _ => query.OrderByDescending(x => x.RequestedAt)
        };

        // Stable ordering for pagination.
        return orderedQuery.ThenByDescending(x => x.Id);
    }

    // =========================================================
    // GET DETAIL - ADMIN / WAREHOUSE
    // Tracking is required because service updates the entity.
    // =========================================================

    private IQueryable<AfterSales> BuildDetailQuery()
    {
        return _dbSet
            .AsTracking()
            .Include(x => x.User)
            .Include(x => x.Order)
            // Tên + SKU của hàng trả: nhân viên kho không đọc được đơn (API đơn chỉ Admin) nên cần ngay trên yêu cầu
            .Include(x => x.Item)
                .ThenInclude(x => x!.ProductVariants)
                    .ThenInclude(x => x.Product)
            .Include(x => x.ExchangeItem)
                .ThenInclude(x => x!.AddOns)
            // Tên + SKU của hàng đổi sang cho màn chi tiết (Admin / kho / khách)
            .Include(x => x.ExchangeItem)
                .ThenInclude(x => x!.ProductVariant)
                    .ThenInclude(x => x.Product)
            .Include(x => x.AfterSalePickUpAddressSnapshot)
            .Include(x => x.AfterSaleDeliveryAddressSnapshot)
            .Include(x => x.Warehouse);
    }

    public async Task<AfterSales?> GetByIdAsync(
        int afterSalesId,
        CancellationToken cancellationToken)
    {
        return await BuildDetailQuery()
            .FirstOrDefaultAsync(
                x => x.Id == afterSalesId,
                cancellationToken);
    }

    public async Task<AfterSales?> GetByIdAsync(int afterSalesId)
    {
        return await BuildDetailQuery()
            .FirstOrDefaultAsync(x => x.Id == afterSalesId);
    }

    // =========================================================
    // GET DETAIL - CUSTOMER
    // Restrict ownership in SQL.
    // =========================================================

    public async Task<AfterSales?> GetByIdForUserAsync(
        int afterSalesId,
        int userId,
        CancellationToken cancellationToken)
    {
        return await BuildDetailQuery()
            .FirstOrDefaultAsync(
                x => x.Id == afterSalesId && x.UserId == userId,
                cancellationToken);
    }

    // =========================================================
    // ADD
    // BaseRepository.AddAsync already tracks the entity.
    // =========================================================

    public async Task<AfterSales> AddAsync(
        AfterSales entity,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await base.AddAsync(entity);
    }

    // =========================================================
    // QUANTITY ALREADY REQUESTED FOR AN ORDER ITEM
    // =========================================================

    public async Task<int>
        GetTotalAfterSalesQuantityByOrderItemIdAsync(
            int orderItemId,
            CancellationToken cancellationToken)
    {
        return await _dbSet
            .Where(x =>
                x.Item.OrderItemId == orderItemId &&
                x.AfterSaleRequestStatus !=
                    AfterSaleRequestStatus.Cancelled &&
                x.AfterSaleRequestStatus !=
                    AfterSaleRequestStatus.Declined &&
                x.AfterSaleRequestStatus !=
                    AfterSaleRequestStatus.ClosedNotReturned)
            .SumAsync(
                x => (int?)x.Item.ReturnQuantity,
                cancellationToken) ?? 0;
    }

    public async Task<List<AfterSales>> GetAwaitingReturnPastHandoverAsync(
        DateTime now,
        int take,
        CancellationToken cancellationToken)
    {
        return await _dbSet
            .AsTracking()
            .Where(x =>
                x.AfterSaleRequestStatus == AfterSaleRequestStatus.Approved &&
                x.InspectionStatus == InspectionStatus.Pending &&
                x.ReturnHandedOverAt == null &&
                x.HandoverOverdueAt == null &&
                x.ReturnHandoverDeadline != null &&
                x.ReturnHandoverDeadline < now)
            .OrderBy(x => x.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<HashSet<int>> GetOpenAfterSaleOrderItemIdsAsync(int orderId)
    {
        var ids = await _dbSet
            .AsNoTracking()
            .Where(x =>
                x.OrderId == orderId &&
                (x.AfterSaleRequestStatus == AfterSaleRequestStatus.Pending ||
                 (x.AfterSaleRequestStatus == AfterSaleRequestStatus.Approved &&
                  x.InspectionStatus == InspectionStatus.Pending)))
            .Select(x => x.Item.OrderItemId)
            .Distinct()
            .ToListAsync();

        return ids.ToHashSet();
    }


    // UPDATE giữ nguyên giá trị: SQL Server giữ khóa dòng tới hết transaction (cùng cách với OrderRepository.LockOrderForUpdateAsync)
    public async Task LockForUpdateAsync(int afterSaleId, CancellationToken cancellationToken)
    {
        if (_storeDbContext.Database.CurrentTransaction == null)
            throw new InvalidOperationException("LockForUpdateAsync phải chạy trong transaction.");

        await _dbSet
            .Where(x => x.Id == afterSaleId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Note, x => x.Note), cancellationToken);
    }

    public async Task<string?> GetOrderCurrencyAsync(int orderId)
    {
        return await _storeDbContext.Set<es.Order>()
            .AsNoTracking()
            .Where(x => x.Id == orderId)
            .Select(x => x.Currency)
            .FirstOrDefaultAsync();
    }

    // Số lượng của 1 dòng hàng đã qua kiểm định đạt ở các after-sale tạo trước (chia giá trị theo đơn vị)
    public async Task<int> GetInspectedUnitsBeforeAsync(int orderItemId, int afterSaleId)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x =>
                x.Id < afterSaleId &&
                x.Item.OrderItemId == orderItemId &&
                x.InspectionStatus == InspectionStatus.Approved)
            .SumAsync(x => x.Item.ReturnQuantity);
    }
}
