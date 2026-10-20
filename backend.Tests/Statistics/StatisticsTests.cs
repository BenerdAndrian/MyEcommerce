using System.Reflection;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Statistics;

// Báo cáo Admin (s15c): khoảng ngày theo giờ shop, doanh thu theo lúc tiền vào/hoàn xong, chuỗi đủ mọi kỳ, top sản phẩm,
// sắp hết hàng. Harness: dời đơn/thanh toán seed vào tháng 03/2020 để tách khỏi dữ liệu khác.
public class StatisticsTests
{
    private static readonly StatisticsOptions Options = new();

    [Fact]
    public void Period_uses_shop_local_days_and_validates_the_range()
    {
        var period = StatisticsRules.ResolvePeriod(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), DateTime.UtcNow, Options);
        // 00:00 giờ VN (UTC+7) = 17:00 UTC hôm trước; to bao gồm cả ngày cuối
        Assert.Equal(new DateTime(2026, 9, 30, 17, 0, 0), period.FromUtc);
        Assert.Equal(new DateTime(2026, 10, 31, 17, 0, 0), period.ToUtcExclusive);
        Assert.Equal(new DateOnly(2026, 10, 2), period.LocalDate(new DateTime(2026, 10, 1, 18, 0, 0)));

        var defaults = StatisticsRules.ResolvePeriod(null, null, new DateTime(2026, 10, 21, 3, 0, 0), Options);
        Assert.Equal((new DateOnly(2026, 9, 22), new DateOnly(2026, 10, 21)), (defaults.From, defaults.To));

        Assert.Throws<BadRequestException>(() => StatisticsRules.ResolvePeriod(new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 1), DateTime.UtcNow, Options));
        Assert.Throws<BadRequestException>(() => StatisticsRules.ResolvePeriod(new DateOnly(2025, 1, 1), new DateOnly(2026, 10, 1), DateTime.UtcNow, Options));
        Assert.Throws<BadRequestException>(() => StatisticsRules.ParseGroupBy("year"));
    }

    [Fact]
    public void Sales_series_has_every_bucket_and_books_money_when_it_moves()
    {
        var period = StatisticsRules.ResolvePeriod(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 14), DateTime.UtcNow, Options);
        var points = StatisticsRules.BuildSalesSeries(period, StatisticsGroupBy.Week,
            orders: [(new DateTime(2026, 10, 1, 1, 0, 0), false), (new DateTime(2026, 10, 6, 1, 0, 0), true)],
            orderPayments: [(new DateTime(2026, 10, 4, 18, 0, 0), 500_000m)],   // 01:00 ngày 05/10 giờ VN → tuần 05/10
            afterSalePayments: [(new DateTime(2026, 10, 9, 1, 0, 0), 20_000m)],
            refunds: [(new DateTime(2026, 10, 13, 1, 0, 0), 100_000m)]);

        // Tuần bắt đầu thứ Hai: 28/09, 05/10, 12/10 (kỳ đầu chứa from = thứ Năm 01/10)
        Assert.Equal([new DateOnly(2026, 9, 28), new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 12)], points.Select(x => x.PeriodStart));
        Assert.Equal((1, 0, 0m), (points[0].Orders, points[0].PaidOrders, points[0].GrossRevenue));
        Assert.Equal((1, 1, 1, 500_000m, 20_000m, 520_000m), (points[1].Orders, points[1].CancelledOrders, points[1].PaidOrders, points[1].GrossRevenue, points[1].AfterSaleRevenue, points[1].NetRevenue));
        Assert.Equal(-100_000m, points[2].NetRevenue);
    }

    [Fact]
    public async Task Overview_top_products_and_low_stock_read_the_real_data()
    {
        await using var app = new AppHarness();
        decimal paidAmount;
        int lowStockVariant;
        await using (var db = app.CreateDbContext())
        {
            // Đơn 2 (seed, đã thanh toán): tạo + trả tiền tháng 03/2020; hoàn xong 50 000 cùng tháng
            var order = await db.Orders.SingleAsync(x => x.Id == 2);
            order.CreatedAt = new DateTime(2020, 3, 10, 3, 0, 0);
            var payment = await db.Set<es.Payment>().SingleAsync(x => x.OrderId == 2);
            payment.PaidAt = new DateTime(2020, 3, 10, 3, 5, 0);
            paidAmount = payment.Amount;
            db.Add(new PaymentRefund
            {
                PaymentId = payment.Id, OrderId = 2, Amount = 50_000m, ProductAmount = 50_000m, Currency = "VND",
                Status = PaymentRefundStatus.Completed, IdempotencyKey = "stats-test", CreatedAt = new DateTime(2020, 3, 11),
                CompletedAt = new DateTime(2020, 3, 12, 2, 0, 0), ProviderReference = "REF"
            });
            // Một tồn kho sắp hết ở hàng đang bán
            var stock = await db.Set<es.Stock>().Include(x => x.ProductVariants).ThenInclude(x => x.Product).Include(x => x.Warehouse)
                .FirstAsync(x => x.ProductVariants.IsActive && x.ProductVariants.Product.IsActive && x.Warehouse.IsActive);
            (stock.OnHand, stock.ReservedQuantity) = (3, 2);
            lowStockVariant = stock.ProductVariantID;
            await db.SaveChangesAsync();
        }

        app.ActAs(1, "Admin");
        var range = new StatisticsQueryDto { From = new DateOnly(2020, 3, 1), To = new DateOnly(2020, 3, 31) };
        var statistics = (IServiceProvider sp) => sp.GetRequiredService<IStatisticsService>();

        var overview = await app.RunAsync(sp => statistics(sp).GetOverviewAsync(range));
        Assert.Equal((1, 1, paidAmount, 50_000m, paidAmount - 50_000m), (overview.Orders, overview.PaidOrders, overview.GrossRevenue, overview.Refunds, overview.NetRevenue));
        Assert.Equal(paidAmount, overview.AverageOrderValue);
        Assert.Equal(1, overview.BuyingCustomers);
        Assert.Equal(1, overview.OrdersByStatus["Confirmed"]);

        var top = await app.RunAsync(sp => statistics(sp).GetTopProductsAsync(new TopProductsQueryDto { From = range.From, To = range.To, SortBy = "revenue" }));
        var line = Assert.Single(top);
        Assert.Equal((3, 1), (line.ProductVariantId, line.QuantitySold));

        var sales = await app.RunAsync(sp => statistics(sp).GetSalesAsync(new SalesQueryDto { From = range.From, To = range.To, GroupBy = "month" }));
        Assert.Equal(paidAmount - 50_000m, Assert.Single(sales.Points).NetRevenue);

        var low = await app.RunAsync(sp => statistics(sp).GetLowStockAsync(new LowStockQueryDto { Threshold = 1 }));
        Assert.Contains(low, x => x.ProductVariantId == lowStockVariant && x.Available == 1);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => statistics(sp).GetLowStockAsync(new LowStockQueryDto { Limit = 0 })));
    }

    [Fact]
    public void Statistics_endpoints_are_admin_only()
    {
        var attribute = typeof(StatisticsController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal("Admin", attribute?.Roles);
    }
}
