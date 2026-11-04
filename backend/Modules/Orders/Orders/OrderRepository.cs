using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class OrderRepository
    : BaseRepository<Order>,
      IOrderRepository
{
    public OrderRepository(StoreDbContext context)
       : base(context)
    {

    }
    
    // Được đánh giá khi đơn đã Completed (policy 7) và item chưa bị trả hết, không phải quà tặng
    // (cùng điều kiện với OrderCompletionRules.CanReview)
    public async Task<bool> HasUserHasPurchasedProduct(int userId, int productId)
    {
        return await _dbSet.AnyAsync(x =>
            x.UserID == userId &&
            x.OrderFulfillmentStatus == OrderFulfillmentStatus.Completed &&
            x.OrderItems.Any(i =>
                i.ProductVariants.ProductID == productId &&
                !i.IsGift && !i.IsAddOnMaterial &&
                i.ReturnedQuantity < i.Quantity));
    }

    // Trong transaction của caller: khóa ghi dòng order + mọi shipment của order (UPDATE giữ nguyên giá trị →
    // giữ khóa tới commit/rollback), rồi đọc lại trạng thái MỚI NHẤT (không dùng entity đã load, có thể cũ).
    // Hai thao tác tranh chấp cùng đơn (hủy / duyệt hủy / hết hạn / đổi địa chỉ / claim mua label) xếp hàng ở đây.
    public async Task<OrderLockState?> LockOrderForUpdateAsync(int orderId, CancellationToken cancellationToken = default)
    {
        if (_storeDbContext.Database.CurrentTransaction == null)
            throw new InvalidOperationException("LockOrderForUpdateAsync phải chạy trong transaction.");

        var locked = await _dbSet
            .Where(x => x.Id == orderId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, x => x.UpdatedAt), cancellationToken);

        if (locked == 0)
            return null;

        var orderWarehouseIds = _storeDbContext.Set<OrderWarehouse>()
            .Where(x => x.OrderId == orderId)
            .Select(x => x.Id);

        await _storeDbContext.Set<OrderWarehouseShipment>()
            .Where(x => orderWarehouseIds.Contains(x.OrderWarehouseId))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, x => x.UpdatedAt), cancellationToken);

        var status = await _dbSet
            .AsNoTracking()
            .Where(x => x.Id == orderId)
            .Select(x => x.OrderFulfillmentStatus)
            .SingleAsync(cancellationToken);

        var holdsCarrierLabel = await _storeDbContext.Set<OrderWarehouseShipment>()
            .AsNoTracking()
            .AnyAsync(x =>
                orderWarehouseIds.Contains(x.OrderWarehouseId) &&
                (x.LabelPurchaseStatus == LabelPurchaseStatus.Purchased ||
                 x.LabelPurchaseStatus == LabelPurchaseStatus.PurchaseInProgress),
                cancellationToken);

        return new OrderLockState(status, holdsCarrierLabel);
    }

    public async Task RemoveFulfillmentAsync(int orderId)
    {
        var warehouses = await _storeDbContext.Set<OrderWarehouse>()
            .Where(x => x.OrderId == orderId)
            .Include(x => x.Items)
                .ThenInclude(x => x.CheckoutShippingData)
            .Include(x => x.Shipments)
                .ThenInclude(x => x.Parcels)
                    .ThenInclude(x => x.ParcelItems)
            .Include(x => x.Shipments)
                .ThenInclude(x => x.ProviderMappings)
                    .ThenInclude(x => x.Parcels)
            .AsSplitQuery()
            .ToListAsync();

        var shipments = warehouses.SelectMany(x => x.Shipments).ToList();
        var providers = shipments.SelectMany(x => x.ProviderMappings).ToList();
        var parcels = shipments.SelectMany(x => x.Parcels).ToList();
        var items = warehouses.SelectMany(x => x.Items).ToList();

        _storeDbContext.RemoveRange(providers.SelectMany(x => x.Parcels));
        _storeDbContext.RemoveRange(providers);
        _storeDbContext.RemoveRange(parcels.SelectMany(x => x.ParcelItems));
        _storeDbContext.RemoveRange(parcels);
        _storeDbContext.RemoveRange(shipments);
        _storeDbContext.RemoveRange(items);
        _storeDbContext.RemoveRange(items.Select(x => x.CheckoutShippingData).Where(x => x != null));
        _storeDbContext.RemoveRange(warehouses);
    }

    public async Task<List<int>> GetUnpaidOnlineOrderIdsExpiredAsync(DateTime now, DateTime legacyCreatedBefore, int take)
    {
        var orderIds = await _storeDbContext.Set<Payment>()
            .AsNoTracking()
            .Where(x =>
                x.AfterSaleId == null &&
                x.PaymentStatus == PaymentStatus.Pending &&
                x.PaymentMethods.PaymentMethodType == PaymentMethodType.Online &&
                x.Orders.OrderFulfillmentStatus == OrderFulfillmentStatus.PendingConfirmation &&
                x.Orders.PaymentStatus != PaymentStatus.Paid &&
                (x.Orders.PaymentExpiresAt != null
                    ? x.Orders.PaymentExpiresAt <= now
                    : x.Orders.CreatedAt < legacyCreatedBefore) &&
                // QueryDR chưa chắc chắn → chờ tới NextReconcileAt (backoff), đơn khác không bị chặn
                (x.NextReconcileAt == null || x.NextReconcileAt <= now))
            .OrderBy(x => x.NextReconcileAt != null)
            .ThenBy(x => x.NextReconcileAt)
            .ThenBy(x => x.OrderId)
            .Select(x => x.OrderId)
            .Take(take)
            .ToListAsync();

        return orderIds.Distinct().ToList();
    }

    public async Task<List<int>> GetOrderIdsWithDueReceiptItemsAsync(DateTime now, int take)
    {
        return await _storeDbContext.Set<OrderItem>()
            .AsNoTracking()
            .Where(x =>
                x.ReceiptStatus == OrderItemReceiptStatus.Delivered &&
                x.AfterSalesDeadline != null &&
                x.AfterSalesDeadline <= now)
            .Select(x => x.OrderID)
            .Distinct()
            .OrderBy(x => x)
            .Take(take)
            .ToListAsync();
    }

    public async Task<List<Order>> GetOrdersByPromotionId(int promotionId)
    {
        var orderIds = _storeDbContext.Set<OrderPromotion>()
            .Where(x => x.PromotionId == promotionId)
            .Select(x => x.OrderId);

        return await _dbSet
            .AsNoTracking()
            .Where(x => orderIds.Contains(x.Id))
            .WithItemDetails()
            .ToListAsync();
    }

    public async Task<List<Order>> GetAllOrdersAsync()
    {
        return await _dbSet.WithItemDetails().ToListAsync();
    }

    // Admin: lọc + phân trang trong SQL (trước trả mọi đơn trong một response)
    public async Task<PagedResult<Order>> QueryOrdersAsync(OrderQueryDto request)
    {
        var query = _dbSet.AsNoTracking()
            .ApplyFilter(request.Status != null, x => x.OrderFulfillmentStatus == request.Status)
            .ApplyFilter(request.PaymentStatus != null, x => x.PaymentStatus == request.PaymentStatus)
            .ApplyFilter(request.UserId != null, x => x.UserID == request.UserId)
            .ApplyFilter(request.SalesChannel != null, x => x.SalesChannel == request.SalesChannel)
            .ApplyFilter(request.StoreId != null, x => x.StoreId == request.StoreId)
            .ApplyFilter(request.From != null, x => x.CreatedAt >= request.From)
            .ApplyFilter(request.To != null, x => x.CreatedAt <= request.To);

        var search = request.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            query = int.TryParse(search, out var orderId)
                ? query.Where(x => x.Id == orderId)
                : query.Where(x => x.ReceiverName.Contains(search) || x.ReceiverPhone.Contains(search));
        }

        // Thứ tự xác định (thêm Id) để Skip/Take + split query không lặp/sót dòng giữa các trang
        query = (request.SortBy?.ToLowerInvariant(), request.Descending) switch
        {
            ("totalamount", true) => query.OrderByDescending(x => x.TotalAmount).ThenByDescending(x => x.Id),
            ("totalamount", false) => query.OrderBy(x => x.TotalAmount).ThenBy(x => x.Id),
            ("createdat", false) => query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id),
            _ => query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
        };

        return await query.WithItemDetails().ToPagedResultAsync(request.CurrentPage, request.PageSize);
    }

    // Chi tiết một đơn của chính khách: điều kiện chủ sở hữu nằm trong SQL (đơn người khác = không tìm thấy)
    public async Task<Order?> GetOrderDetailAsync(int orderId, int? userId)
    {
        return await _dbSet.AsNoTracking()
            .Where(x => x.Id == orderId && (userId == null || x.UserID == userId))
            .WithItemDetails()
            .Include(x => x.OrderWarehouses)
                .ThenInclude(x => x.Warehouse)
            .Include(x => x.OrderWarehouses)
                .ThenInclude(x => x.Shipments.Where(s => s.AftersaleId == null))
                    .ThenInclude(x => x.Parcels)
            .FirstOrDefaultAsync();
    }

    public async Task<List<Order>> GetOrdersByUserIdAsync(int userId)
    {
        return await _dbSet.AsNoTracking()
            .Where(x => x.UserID == userId)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .WithItemDetails()
            .ToListAsync();
    }

    public async Task<Order?> GetByIdWithItemsAsync(int orderId)
    {
        return await _dbSet
            .Include(x => x.OrderItems)
            .FirstOrDefaultAsync(x => x.Id == orderId);
    }

    public async Task<Order?> GetWithFulfillmentAsync(int orderId)
    {
        return await _dbSet
            .Include(x => x.OrderItems)
                .ThenInclude(x => x.AddOns)
            .Include(x => x.OrderWarehouses)
                .ThenInclude(x => x.Items)
            .Include(x => x.OrderWarehouses)
                .ThenInclude(x => x.Shipments)
                    .ThenInclude(x => x.Parcels)
                        .ThenInclude(x => x.ParcelItems)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == orderId);
    }

    public async Task AddOrderPromotionAsync(OrderPromotion orderPromotion)
    {
        await _storeDbContext.Set<OrderPromotion>().AddAsync(orderPromotion);
    }

    public async Task<List<OrderPromotion>> GetOrderPromotionsAsync(int orderId)
    {
        return await _storeDbContext.Set<OrderPromotion>()
            .Where(x => x.OrderId == orderId)
            .ToListAsync();
    }

    public async Task<List<Order>> GetOrdersByCouponIdAsync(int couponId)
    {
        var orderIds = _storeDbContext.Set<OrderPromotion>()
            .Where(x => x.PromotionCouponId == couponId)
            .Select(x => x.OrderId);

        return await _dbSet
            .AsNoTracking()
            .Where(x => orderIds.Contains(x.Id))
            .WithItemDetails()
            .ToListAsync();
    }

    public async Task<List<Order>> GetVoucherOrdersByVoucherIdAsync(int voucherId)
    {
        var orderIds = _storeDbContext.Set<OrderPromotion>()
            .Where(x => x.PromotionVoucherId == voucherId)
            .Select(x => x.OrderId);

        return await _dbSet
            .AsNoTracking()
            .Where(x => orderIds.Contains(x.Id))
            .WithItemDetails()
            .ToListAsync();
    }
}

internal static class OrderItemDetailQuery
{
    // Dữ liệu OrderResponseDto cần cho từng item: tên sản phẩm, SKU, option (thiếu Product → ProductName null).
    // Ảnh variant + ảnh chung sản phẩm cho ImageUrl (ProductImageRules). Nhiều Include collection → split query
    // (tránh JOIN nhân số dòng: item × ảnh × option).
    public static IQueryable<Order> WithItemDetails(this IQueryable<Order> orders) =>
        orders
            .Include(x => x.OrderItems)
                .ThenInclude(x => x.ProductVariants)
                    .ThenInclude(x => x.Product)
                        .ThenInclude(x => x.ProductImages)
            .Include(x => x.OrderItems)
                .ThenInclude(x => x.ProductVariants)
                    .ThenInclude(x => x.ProductImages)
            .AsSplitQuery()
            .Include(x => x.OrderItems)
                .ThenInclude(x => x.ProductVariants)
                    .ThenInclude(x => x.ProductVariantValues)
                        .ThenInclude(x => x.OptionValue)
                            .ThenInclude(x => x.ProductOptions)
            // s15r: add-on của dòng (bản chụp)
            .Include(x => x.OrderItems)
                .ThenInclude(x => x.AddOns)
            // s15v 1d: tùy chọn chế biến của dòng (bản chụp)
            .Include(x => x.OrderItems)
                .ThenInclude(x => x.Modifiers);
}

// Trạng thái mới nhất của order sau khi đã khóa (LockOrderForUpdateAsync)
public sealed record OrderLockState(OrderFulfillmentStatus Status, bool HoldsCarrierLabel);
