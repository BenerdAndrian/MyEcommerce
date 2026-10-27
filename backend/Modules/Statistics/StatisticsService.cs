using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

// Báo cáo cho Admin (s15c). Chỉ đọc (AsNoTracking), mỗi chỉ số là 1 truy vấn có lọc khoảng thời gian (dùng index
// CreatedAt/PaidAt/CompletedAt), gom nhóm theo ngày địa phương trong bộ nhớ (StatisticsRules) vì múi giờ shop
// không dịch sang SQL được trên mọi provider. Khoảng tối đa Statistics:MaxRangeDays giới hạn số dòng đọc.
public interface IStatisticsService
{
    Task<StatisticsOverviewDto> GetOverviewAsync(StatisticsQueryDto query, CancellationToken cancellationToken = default);
    Task<SalesSeriesDto> GetSalesAsync(SalesQueryDto query, CancellationToken cancellationToken = default);
    Task<List<TopProductDto>> GetTopProductsAsync(TopProductsQueryDto query, CancellationToken cancellationToken = default);
    Task<List<LowStockItemDto>> GetLowStockAsync(LowStockQueryDto query, CancellationToken cancellationToken = default);
    Task<ProfitReportDto> GetProfitAsync(StatisticsQueryDto query, CancellationToken cancellationToken = default);
}

public class StatisticsService(
    StoreDbContext db,
    IOptions<StatisticsOptions> options,
    IOptions<StoreCurrencyOptions> currency,
    TimeProvider timeProvider) : IStatisticsService
{
    // Tiền đã vào (kể cả sau đó hoàn một phần / toàn bộ: phần hoàn tính ở Refunds)
    private static readonly PaymentStatus[] MoneyReceived = [PaymentStatus.Paid, PaymentStatus.PartiallyRefunded, PaymentStatus.Refunded];

    private StatisticsPeriod Period(StatisticsQueryDto query) =>
        StatisticsRules.ResolvePeriod(query.From, query.To, timeProvider.GetUtcNow().UtcDateTime, options.Value);

    private string Currency => CurrencyPrecision.Normalize(currency.Value.BaseCurrency);

    public async Task<StatisticsOverviewDto> GetOverviewAsync(StatisticsQueryDto query, CancellationToken cancellationToken = default)
    {
        var period = Period(query);

        var orders = await OrdersCreatedIn(period, query)
            .GroupBy(x => x.OrderFulfillmentStatus)
            .Select(x => new { Status = x.Key, Count = x.Count() })
            .ToListAsync(cancellationToken);

        var paid = await OrderPaymentsIn(period, query)
            .Select(x => new { x.Amount, x.Orders.UserID, x.Orders.ShippingFee, x.Orders.DiscountAmount })
            .ToListAsync(cancellationToken);

        // Cộng trong bộ nhớ: SQLite không SUM được decimal; số dòng đã giới hạn bởi khoảng thời gian
        var afterSale = (await AfterSalePaymentsIn(period, query).Select(x => x.Amount).ToListAsync(cancellationToken)).Sum();
        var refunds = (await RefundsCompletedIn(period, query).Select(x => x.Amount).ToListAsync(cancellationToken)).Sum();

        var newCustomers = await db.Set<User>().AsNoTracking()
            .CountAsync(x => x.CreatedAt >= period.FromUtc && x.CreatedAt < period.ToUtcExclusive &&
                x.DeletedAt == null && x.Role.RoleName == "Customer", cancellationToken);

        var gross = paid.Sum(x => x.Amount);
        return new StatisticsOverviewDto
        {
            From = period.From,
            To = period.To,
            Currency = Currency,
            Orders = orders.Sum(x => x.Count),
            OrdersByStatus = orders.OrderBy(x => x.Status).ToDictionary(x => x.Status.ToString(), x => x.Count),
            CancelledOrders = orders.Where(x => x.Status == OrderFulfillmentStatus.Cancelled).Sum(x => x.Count),
            PaidOrders = paid.Count,
            GrossRevenue = gross,
            AfterSaleRevenue = afterSale,
            Refunds = refunds,
            NetRevenue = gross + afterSale - refunds,
            AverageOrderValue = paid.Count == 0 ? 0m : CurrencyPrecision.Round(gross / paid.Count, Currency),
            ShippingFeesCollected = paid.Sum(x => x.ShippingFee),
            DiscountsGiven = paid.Sum(x => x.DiscountAmount),
            NewCustomers = newCustomers,
            // Khách vãng lai (POS) không có tài khoản: không tính là khách mua
            BuyingCustomers = paid.Where(x => x.UserID != null).Select(x => x.UserID).Distinct().Count()
        };
    }

    public async Task<SalesSeriesDto> GetSalesAsync(SalesQueryDto query, CancellationToken cancellationToken = default)
    {
        var period = Period(query);
        var groupBy = StatisticsRules.ParseGroupBy(query.GroupBy);

        var orders = await OrdersCreatedIn(period, query)
            .Select(x => new { x.CreatedAt, Cancelled = x.OrderFulfillmentStatus == OrderFulfillmentStatus.Cancelled })
            .ToListAsync(cancellationToken);
        var orderPayments = await OrderPaymentsIn(period, query).Select(x => new { PaidAt = x.PaidAt!.Value, x.Amount }).ToListAsync(cancellationToken);
        var afterSalePayments = await AfterSalePaymentsIn(period, query).Select(x => new { PaidAt = x.PaidAt!.Value, x.Amount }).ToListAsync(cancellationToken);
        var refunds = await RefundsCompletedIn(period, query).Select(x => new { CompletedAt = x.CompletedAt!.Value, x.Amount }).ToListAsync(cancellationToken);

        return new SalesSeriesDto
        {
            From = period.From,
            To = period.To,
            GroupBy = groupBy.ToString().ToLowerInvariant(),
            Currency = Currency,
            Points = StatisticsRules.BuildSalesSeries(period, groupBy,
                orders.Select(x => (x.CreatedAt, x.Cancelled)),
                orderPayments.Select(x => (x.PaidAt, x.Amount)),
                afterSalePayments.Select(x => (x.PaidAt, x.Amount)),
                refunds.Select(x => (x.CompletedAt, x.Amount)))
        };
    }

    public async Task<List<TopProductDto>> GetTopProductsAsync(TopProductsQueryDto query, CancellationToken cancellationToken = default)
    {
        var period = Period(query);
        if (query.Limit is < 1 or > 50)
            throw new BadRequestException("Limit phải từ 1 đến 50.");
        var byRevenue = query.SortBy?.Trim().ToLowerInvariant() switch
        {
            null or "" or "quantity" => false,
            "revenue" => true,
            _ => throw new BadRequestException("sortBy không hợp lệ (quantity | revenue).")
        };

        var paidOrderIds = OrderPaymentsIn(period, query).Select(x => x.OrderId);
        var items = await db.Set<OrderItem>().AsNoTracking()
            .Where(x => !x.IsGift && !x.IsAddOnMaterial && paidOrderIds.Contains(x.OrderID))
            .Select(x => new
            {
                x.ProductVariantID,
                x.ProductVariants.ProductID,
                x.ProductVariants.Product.ProductName,
                x.ProductVariants.SKU,
                x.Quantity,
                x.ReturnedQuantity,
                x.UnitPrice,
                x.ProductDiscountAmount,
                x.LoyaltyDiscountAmount   // s15q: giảm bằng điểm cũng không phải doanh thu tiền
            })
            .ToListAsync(cancellationToken);

        var rows = items
            .GroupBy(x => x.ProductVariantID)
            .Select(g => new TopProductDto
            {
                ProductVariantId = g.Key,
                ProductId = g.First().ProductID,
                ProductName = g.First().ProductName,
                Sku = g.First().SKU,
                QuantitySold = g.Sum(x => x.Quantity),
                QuantityReturned = g.Sum(x => x.ReturnedQuantity),
                // Cùng công thức tiền hàng thực trả với hoàn tiền (OrderItemPricing.PaidProductAmount)
                Revenue = g.Sum(x => OrderItemPricing.PaidProductAmount(new OrderItem
                {
                    UnitPrice = x.UnitPrice,
                    Quantity = x.Quantity,
                    ProductDiscountAmount = x.ProductDiscountAmount,
                    LoyaltyDiscountAmount = x.LoyaltyDiscountAmount
                }))
            });

        return (byRevenue
                ? rows.OrderByDescending(x => x.Revenue).ThenByDescending(x => x.QuantitySold)
                : rows.OrderByDescending(x => x.QuantitySold).ThenByDescending(x => x.Revenue))
            .ThenBy(x => x.ProductVariantId)
            .Take(query.Limit)
            .ToList();
    }

    public async Task<List<LowStockItemDto>> GetLowStockAsync(LowStockQueryDto query, CancellationToken cancellationToken = default)
    {
        if (query.Threshold is < 0 or > 100_000)
            throw new BadRequestException("Threshold phải từ 0 đến 100000.");
        if (query.Limit is < 1 or > 200)
            throw new BadRequestException("Limit phải từ 1 đến 200.");

        // Chỉ hàng đang bán ở kho đang hoạt động (hàng ngừng bán sắp hết không cần nhập thêm)
        var stocks = db.Set<Stock>().AsNoTracking()
            .Where(x => x.OnHand - x.ReservedQuantity <= query.Threshold &&
                x.ProductVariants.IsActive && x.ProductVariants.Product.IsActive && x.Warehouse.IsActive);
        if (query.WarehouseId is { } warehouseId)
            stocks = stocks.Where(x => x.WarehouseID == warehouseId);

        return await stocks
            .OrderBy(x => x.OnHand - x.ReservedQuantity)
            .ThenBy(x => x.ProductVariantID)
            .Take(query.Limit)
            .Select(x => new LowStockItemDto
            {
                ProductVariantId = x.ProductVariantID,
                ProductName = x.ProductVariants.Product.ProductName,
                Sku = x.ProductVariants.SKU,
                WarehouseId = x.WarehouseID,
                WarehouseName = x.Warehouse.WarehouseName,
                OnHand = x.OnHand,
                Reserved = x.ReservedQuantity,
                Available = x.OnHand - x.ReservedQuantity
            })
            .ToListAsync(cancellationToken);
    }

    // P2: giá vốn từ sổ kho (InventoryService ghi UnitCost ở mọi lần xuất bán / nhập lại hàng trả)
    public async Task<ProfitReportDto> GetProfitAsync(StatisticsQueryDto query, CancellationToken cancellationToken = default)
    {
        var period = Period(query);
        var overview = await GetOverviewAsync(query, cancellationToken);

        var movementQuery = db.Set<InventoryTransaction>().AsNoTracking()
            .Where(x => x.CreatedAt >= period.FromUtc && x.CreatedAt < period.ToUtcExclusive &&
                        (x.Type == InventoryTransactionType.Sale || (x.Type == InventoryTransactionType.Return && x.OrderID != null)));
        if (IsScoped(query))
        {
            // Giá vốn chỉ của đơn thuộc kênh / cửa hàng đang xem
            var orderIds = ScopedOrders(query).Select(x => x.Id);
            movementQuery = movementQuery.Where(x => x.OrderID != null && orderIds.Contains(x.OrderID.Value));
        }
        var movements = await movementQuery
            .Select(x => new { x.Type, x.Quantity, x.UnitCost })
            .ToListAsync(cancellationToken);

        var sold = movements.Where(x => x.Type == InventoryTransactionType.Sale).ToList();
        var returned = movements.Where(x => x.Type == InventoryTransactionType.Return).ToList();
        var cogs = CurrencyPrecision.Round(
            sold.Sum(x => x.Quantity * (x.UnitCost ?? 0m)) - returned.Sum(x => x.Quantity * (x.UnitCost ?? 0m)), Currency);

        // Giá trị tồn luôn là toàn bộ kho (kho cửa hàng cũng bán online, S3); tồn theo kho: low-stock?warehouseId
        var stock = await db.Set<es.Stock>().AsNoTracking()
            .Where(x => x.OnHand > 0)
            .Select(x => new { x.ProductVariantID, x.OnHand })
            .ToListAsync(cancellationToken);
        var costs = await db.Set<VariantCost>().AsNoTracking()
            .ToDictionaryAsync(x => x.ProductVariantId, x => x.AverageCost, cancellationToken);

        var grossProfit = overview.NetRevenue - cogs;
        return new ProfitReportDto
        {
            From = period.From,
            To = period.To,
            Currency = Currency,
            NetRevenue = overview.NetRevenue,
            CostOfGoodsSold = cogs,
            GrossProfit = grossProfit,
            GrossMarginPercent = overview.NetRevenue == 0 ? null : Math.Round(grossProfit * 100m / overview.NetRevenue, 2),
            UnitsSold = sold.Sum(x => x.Quantity),
            UnitsReturnedToStock = returned.Sum(x => x.Quantity),
            UnitsSoldWithoutCost = sold.Where(x => x.UnitCost == null).Sum(x => x.Quantity),
            InventoryValue = CurrencyPrecision.Round(stock.Where(x => costs.ContainsKey(x.ProductVariantID)).Sum(x => x.OnHand * costs[x.ProductVariantID]), Currency),
            UnitsInStockWithoutCost = stock.Where(x => !costs.ContainsKey(x.ProductVariantID)).Sum(x => x.OnHand)
        };
    }

    // POS (business rule 39): mọi báo cáo lọc theo kênh bán / cửa hàng qua đúng một chỗ này
    private static bool IsScoped(StatisticsQueryDto query) => query.SalesChannel != null || query.StoreId != null;

    private IQueryable<Order> ScopedOrders(StatisticsQueryDto query) =>
        db.Set<Order>().AsNoTracking()
            .Where(x => query.SalesChannel == null || x.SalesChannel == query.SalesChannel)
            .Where(x => query.StoreId == null || x.StoreId == query.StoreId);

    private IQueryable<Order> OrdersCreatedIn(StatisticsPeriod period, StatisticsQueryDto query) =>
        ScopedOrders(query).Where(x => x.CreatedAt >= period.FromUtc && x.CreatedAt < period.ToUtcExclusive);

    private IQueryable<Payment> PaymentsIn(StatisticsPeriod period, StatisticsQueryDto query)
    {
        var payments = db.Set<Payment>().AsNoTracking().Where(x => x.PaidAt != null && x.PaidAt >= period.FromUtc &&
            x.PaidAt < period.ToUtcExclusive && MoneyReceived.Contains(x.PaymentStatus));
        if (!IsScoped(query))
            return payments;
        var orderIds = ScopedOrders(query).Select(x => x.Id);
        return payments.Where(x => orderIds.Contains(x.OrderId));
    }

    private IQueryable<Payment> OrderPaymentsIn(StatisticsPeriod period, StatisticsQueryDto query) =>
        PaymentsIn(period, query).Where(x => x.Purpose == PaymentPurpose.Order);

    private IQueryable<Payment> AfterSalePaymentsIn(StatisticsPeriod period, StatisticsQueryDto query) =>
        PaymentsIn(period, query).Where(x => x.Purpose != PaymentPurpose.Order);

    private IQueryable<PaymentRefund> RefundsCompletedIn(StatisticsPeriod period, StatisticsQueryDto query)
    {
        var refunds = db.Set<PaymentRefund>().AsNoTracking().Where(x => x.Status == PaymentRefundStatus.Completed &&
            x.CompletedAt != null && x.CompletedAt >= period.FromUtc && x.CompletedAt < period.ToUtcExclusive);
        if (!IsScoped(query))
            return refunds;
        var orderIds = ScopedOrders(query).Select(x => x.Id);
        return refunds.Where(x => orderIds.Contains(x.OrderId));
    }
}
