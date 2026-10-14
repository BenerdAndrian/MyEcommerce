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
    
    // Được đánh giá khi đã nhận sản phẩm (item đã giao, chưa bị trả hết, không phải quà tặng)
    public async Task<bool> HasUserHasPurchasedProduct(int userId, int productId)
    {
        return await _dbSet.AnyAsync(x =>
            x.UserID == userId &&
            x.OrderFulfillmentStatus != OrderFulfillmentStatus.Cancelled &&
            x.OrderItems.Any(i =>
                i.ProductVariants.ProductID == productId &&
                !i.IsGift &&
                (i.ReceiptStatus == OrderItemReceiptStatus.Delivered ||
                 i.ReceiptStatus == OrderItemReceiptStatus.Confirmed ||
                 i.ReceiptStatus == OrderItemReceiptStatus.AutoConfirmed)));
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

    public async Task<List<int>> GetUnpaidOnlineOrderIdsCreatedBeforeAsync(DateTime cutoff, int take)
    {
        return await _storeDbContext.Set<Payment>()
            .AsNoTracking()
            .Where(x =>
                x.PaymentStatus == PaymentStatus.Pending &&
                x.PaymentMethods.PaymentMethodType == PaymentMethodType.Online &&
                x.Orders.OrderFulfillmentStatus == OrderFulfillmentStatus.PendingConfirmation &&
                x.Orders.PaymentStatus != PaymentStatus.Paid &&
                x.Orders.CreatedAt < cutoff)
            .Select(x => x.OrderId)
            .Distinct()
            .OrderBy(x => x)
            .Take(take)
            .ToListAsync();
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
            .Include(x => x.OrderItems)
            .ThenInclude(x => x.ProductVariants)
            .ThenInclude(x => x.ProductVariantValues)
            .ThenInclude(x => x.OptionValue)
            .ThenInclude(x => x.ProductOptions)
            .ToListAsync();
    }

    public async Task<List<Order>> GetAllOrdersAsync()
    {
        return await _dbSet.Include(x => x.OrderItems)
       .ThenInclude(x => x.ProductVariants)
       .ThenInclude(x => x.ProductVariantValues)
       .ThenInclude(x => x.OptionValue)
       .ThenInclude(x => x.ProductOptions)
       .ToListAsync();
    }

    public async Task<List<Order>> GetOrdersByUserIdAsync(int userId)
    {
        return await
         _dbSet.Include(x => x.OrderItems)
                    .ThenInclude(x => x.ProductVariants)
                    .ThenInclude(x => x.Product)
                    .Include(x => x.OrderItems)
                    .ThenInclude(x => x.ProductVariants)
                    .ThenInclude(x => x.ProductVariantValues)
                    .ThenInclude(x => x.OptionValue)
                    .ThenInclude(x => x.ProductOptions)
                    .Where(x => x.UserID == userId).ToListAsync();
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
            .Include(x => x.OrderItems)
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
            .Include(x => x.OrderItems)
            .ToListAsync();
    }
}
