using backend.Tests.Fakes;
using backend.Tests.Infrastructure;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

namespace backend.Tests.Promotions;

// Integration (SQLite): giữ chỗ / dùng / trả lượt promotion với bộ đếm cập nhật nguyên tử
public class PromotionUsageLifecycleTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 10, 13, 8, 0, 0, DateTimeKind.Utc);

    private readonly SqliteTestDb _db = new();


    public void Dispose() => _db.Dispose();

    private sealed class Scope : IDisposable
    {
        public Scope(SqliteTestDb db)
        {
            Context = db.CreateContext();
            UnitOfWork = new UnitOfWork(Context);
            Repository = new PromotionUsageRepository(Context);
            Service = new PromotionUsageService(
                Repository,
                new UserVoucherRepository(Context),
                UnitOfWork,
                new FixedTimeProvider(Now));
        }

        public StoreDbContext Context { get; }
        public UnitOfWork UnitOfWork { get; }
        public PromotionUsageRepository Repository { get; }
        public PromotionUsageService Service { get; }

        public async Task InTransactionAsync(Func<Task> action)
        {
            await UnitOfWork.BeginTransactionAsync();
            try
            {
                await action();
                await UnitOfWork.SaveChangesAsync();
                await UnitOfWork.CommitTransactionAsync();
            }
            catch
            {
                await UnitOfWork.RollbackTransactionAsync();
                throw;
            }
        }

        public void Dispose() => Context.Dispose();
    }

    private Scope NewScope() => new(_db);

    private async Task<Promotion> AddPromotionAsync(int? usageLimit = null)
    {
        using var context = _db.CreateContext();
        var promotion = new Promotion
        {
            PromotionCode = "P" + Guid.NewGuid().ToString("N")[..8],
            PromotionName = "Promo",
            IsActive = true,
            StartedAt = Now.AddDays(-1),
            UsageLimit = usageLimit
        };
        context.Add(promotion);
        await context.SaveChangesAsync();
        return promotion;
    }

    private async Task<(PromotionVoucher Voucher, UserVoucher UserVoucher)> AddVoucherAsync(int promotionId, int usageLimit)
    {
        using var context = _db.CreateContext();
        var voucher = new PromotionVoucher
        {
            PromotionId = promotionId,
            VoucherName = "V",
            VoucherCode = "V" + Guid.NewGuid().ToString("N")[..8],
            Description = "",
            StartedAt = Now.AddDays(-1),
            UsageLimit = usageLimit
        };
        context.Add(voucher);
        await context.SaveChangesAsync();

        var userVoucher = new UserVoucher { PromotionVoucherId = voucher.Id, UserId = 3, IssuedAt = Now.AddDays(-1) };
        context.Add(userVoucher);
        await context.SaveChangesAsync();
        return (voucher, userVoucher);
    }

    private async Task<PromotionCoupon> AddCouponAsync(int promotionId, int? usageLimit)
    {
        using var context = _db.CreateContext();
        var coupon = new PromotionCoupon
        {
            PromotionId = promotionId,
            Code = "C" + Guid.NewGuid().ToString("N")[..8],
            Description = "",
            StartedAt = Now.AddDays(-1),
            UsageLimit = usageLimit
        };
        context.Add(coupon);
        await context.SaveChangesAsync();
        return coupon;
    }

    private async Task<Order> AddOrderAsync(params (int VariantId, int Quantity)[] items)
    {
        using var context = _db.CreateContext();
        var order = new Order
        {
            UserID = 3,
            ReceiverName = "A",
            ReceiverPhone = "1",
            ShippingAddress = "x",
            ShippingAddressDetail = "x",
            ShippingCountryId = 243,
            ShippingMethodId = 1,
            OrderFulfillmentStatus = OrderFulfillmentStatus.PendingConfirmation,
            OrderItems = items
                .Select(x => new OrderItem { ProductVariantID = x.VariantId, Quantity = x.Quantity, WarehouseId = 1, UnitPrice = 100_000m })
                .ToList()
        };
        context.Add(order);
        await context.SaveChangesAsync();
        return order;
    }

    private static PromotionEvaluationResultDto ItemPromotion(int variantId, int promotionId) => new()
    {
        Items =
        [
            new PromotionItemEvaluateResultDto
            {
                ProductVariantId = variantId,
                Promotions = [new PromotionResultDto { PromotionId = promotionId, PromotionName = "p" }]
            }
        ],
        Order = new OrderPromotionEvaluateResultDto()
    };

    private static PromotionEvaluationResultDto OrderPromotion(int promotionId) => new()
    {
        Order = new OrderPromotionEvaluateResultDto
        {
            Promotions = [new PromotionResultDto { PromotionId = promotionId, PromotionName = "p" }]
        }
    };

    private async Task ReserveAsync(Order order, PromotionEvaluationResultDto evaluation,
        PromotionVoucher? voucher = null, PromotionCoupon? coupon = null)
    {
        using var scope = NewScope();
        var tracked = await scope.Context.Orders.Include(x => x.OrderItems).SingleAsync(x => x.Id == order.Id);
        await scope.InTransactionAsync(() => scope.Service.ReserveForOrderAsync(
            tracked,
            evaluation,
            voucher == null ? [] : [voucher],
            coupon == null ? [] : [coupon]));
    }

    private async Task SettleAsync(int orderId, Action<List<OrderItem>> arrange, ISet<int>? open = null)
    {
        using var scope = NewScope();
        var order = await scope.Context.Orders.Include(x => x.OrderItems).SingleAsync(x => x.Id == orderId);
        arrange(order.OrderItems.OrderBy(x => x.Id).ToList());
        await scope.InTransactionAsync(() => scope.Service.SettleAsync(order, open ?? new HashSet<int>(), "test"));
    }

    private async Task<T> ReadAsync<T>(Func<StoreDbContext, Task<T>> read)
    {
        using var context = _db.CreateContext();
        return await read(context);
    }

    [Fact]
    public async Task Reservation_counts_against_the_usage_limit_and_blocks_overuse()
    {
        var promotion = await AddPromotionAsync(usageLimit: 1);
        var first = await AddOrderAsync((1, 1));
        var second = await AddOrderAsync((1, 1));

        await ReserveAsync(first, ItemPromotion(1, promotion.Id));

        await Assert.ThrowsAsync<BadRequestException>(() =>
            ReserveAsync(second, ItemPromotion(1, promotion.Id)));

        var saved = await ReadAsync(c => c.Promotion.AsNoTracking().SingleAsync(x => x.Id == promotion.Id));
        Assert.Equal(1, saved.Reserve);
        Assert.Equal(0, saved.UsedCount);

        // The failed order left nothing behind (transaction rolled back)
        Assert.False(await ReadAsync(c => c.PromotionUsageReservations.AnyAsync(x => x.OrderId == second.Id)));
    }

    [Fact]
    public async Task Voucher_reservation_marks_user_voucher_used_and_cancel_releases_everything()
    {
        var promotion = await AddPromotionAsync();
        var (voucher, userVoucher) = await AddVoucherAsync(promotion.Id, usageLimit: 5);
        var order = await AddOrderAsync((1, 1));

        await ReserveAsync(order, ItemPromotion(1, promotion.Id), voucher: voucher);

        Assert.Equal(1, (await ReadAsync(c => c.PromotionVoucher.AsNoTracking().SingleAsync(x => x.Id == voucher.Id))).ReserveQuantity);
        Assert.True((await ReadAsync(c => c.UserVoucher.AsNoTracking().SingleAsync(x => x.Id == userVoucher.Id))).IsUsed);

        using (var scope = NewScope())
        {
            await scope.InTransactionAsync(() => scope.Service.ReleaseAllAsync(order.Id, "Hủy đơn hàng"));
        }

        var savedVoucher = await ReadAsync(c => c.PromotionVoucher.AsNoTracking().SingleAsync(x => x.Id == voucher.Id));
        Assert.Equal(0, savedVoucher.ReserveQuantity);
        Assert.Equal(0, savedVoucher.UsedCount);
        Assert.False((await ReadAsync(c => c.UserVoucher.AsNoTracking().SingleAsync(x => x.Id == userVoucher.Id))).IsUsed);

        var reservation = await ReadAsync(c => c.PromotionUsageReservations.AsNoTracking().SingleAsync(x => x.OrderId == order.Id));
        Assert.Equal(PromotionUsageStatus.Released, reservation.Status);
        Assert.Equal(2, await ReadAsync(c => c.PromotionUsageEvents.CountAsync(x => x.PromotionUsageReservationId == reservation.Id)));
    }

    [Fact]
    public async Task Same_user_voucher_cannot_be_reserved_by_two_orders()
    {
        var promotion = await AddPromotionAsync();
        var (voucher, _) = await AddVoucherAsync(promotion.Id, usageLimit: 10);
        var first = await AddOrderAsync((1, 1));
        var second = await AddOrderAsync((1, 1));

        await ReserveAsync(first, ItemPromotion(1, promotion.Id), voucher: voucher);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            ReserveAsync(second, ItemPromotion(1, promotion.Id), voucher: voucher));

        Assert.Equal(1, (await ReadAsync(c => c.PromotionVoucher.AsNoTracking().SingleAsync(x => x.Id == voucher.Id))).ReserveQuantity);
    }

    [Fact]
    public async Task Coupon_reserved_count_enforces_limit()
    {
        var promotion = await AddPromotionAsync();
        var coupon = await AddCouponAsync(promotion.Id, usageLimit: 1);

        await ReserveAsync(await AddOrderAsync((1, 1)), ItemPromotion(1, promotion.Id), coupon: coupon);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            ReserveAsync(AddOrderAsync((1, 1)).Result, ItemPromotion(1, promotion.Id), coupon: coupon));

        var saved = await ReadAsync(c => c.PromotionCoupon.AsNoTracking().SingleAsync(x => x.Id == coupon.Id));
        Assert.Equal(1, saved.ReservedCount);
        Assert.Equal(0, saved.UsedCount);
    }

    [Fact]
    public async Task Usage_stays_reserved_until_every_covered_item_is_final_then_is_consumed_once()
    {
        var promotion = await AddPromotionAsync();
        var (voucher, _) = await AddVoucherAsync(promotion.Id, usageLimit: 5);
        var order = await AddOrderAsync((1, 1), (3, 1));

        await ReserveAsync(order, OrderPromotion(promotion.Id), voucher: voucher);

        // Item 1 confirmed, item 2 still inside its 5-day window -> keep
        await SettleAsync(order.Id, items =>
        {
            items[0].ReceiptStatus = OrderItemReceiptStatus.Confirmed;
            items[1].ReceiptStatus = OrderItemReceiptStatus.Delivered;
        });
        Assert.Equal(PromotionUsageStatus.Reserved,
            (await ReadAsync(c => c.PromotionUsageReservations.AsNoTracking().SingleAsync(x => x.OrderId == order.Id))).Status);

        // Both final -> consumed
        await SettleAsync(order.Id, items => items[1].ReceiptStatus = OrderItemReceiptStatus.AutoConfirmed);

        // Duplicate event / second worker run -> no second consumption
        await SettleAsync(order.Id, _ => { });

        var savedVoucher = await ReadAsync(c => c.PromotionVoucher.AsNoTracking().SingleAsync(x => x.Id == voucher.Id));
        Assert.Equal(0, savedVoucher.ReserveQuantity);
        Assert.Equal(1, savedVoucher.UsedCount);

        var savedPromotion = await ReadAsync(c => c.Promotion.AsNoTracking().SingleAsync(x => x.Id == promotion.Id));
        Assert.Equal(0, savedPromotion.Reserve);
        Assert.Equal(1, savedPromotion.UsedCount);

        Assert.Equal(PromotionUsageStatus.Consumed,
            (await ReadAsync(c => c.PromotionUsageReservations.AsNoTracking().SingleAsync(x => x.OrderId == order.Id))).Status);
    }

    [Fact]
    public async Task Order_level_voucher_is_released_only_when_every_covered_item_is_returned()
    {
        var promotion = await AddPromotionAsync();
        var (voucher, userVoucher) = await AddVoucherAsync(promotion.Id, usageLimit: 5);
        var order = await AddOrderAsync((1, 1), (3, 2));

        await ReserveAsync(order, OrderPromotion(promotion.Id), voucher: voucher);

        // Item 1 fully returned, item 2 has an open after-sale request -> keep
        var orderItemIds = (await ReadAsync(c => c.OrderItems.Where(x => x.OrderID == order.Id).OrderBy(x => x.Id).Select(x => x.Id).ToListAsync()));
        await SettleAsync(order.Id, items =>
        {
            items[0].ReturnedQuantity = 1;
            items[0].ReceiptStatus = OrderItemReceiptStatus.Returned;
            items[1].ReceiptStatus = OrderItemReceiptStatus.Delivered;
        }, open: new HashSet<int> { orderItemIds[1] });
        Assert.Equal(PromotionUsageStatus.Reserved,
            (await ReadAsync(c => c.PromotionUsageReservations.AsNoTracking().SingleAsync(x => x.OrderId == order.Id))).Status);

        // Item 2 also fully returned -> release, voucher goes back to the user
        await SettleAsync(order.Id, items =>
        {
            items[0].ReturnedQuantity = 1;
            items[0].ReceiptStatus = OrderItemReceiptStatus.Returned;
            items[1].ReturnedQuantity = 2;
            items[1].ReceiptStatus = OrderItemReceiptStatus.Returned;
        });

        Assert.Equal(PromotionUsageStatus.Released,
            (await ReadAsync(c => c.PromotionUsageReservations.AsNoTracking().SingleAsync(x => x.OrderId == order.Id))).Status);
        Assert.False((await ReadAsync(c => c.UserVoucher.AsNoTracking().SingleAsync(x => x.Id == userVoucher.Id))).IsUsed);
        var savedVoucher = await ReadAsync(c => c.PromotionVoucher.AsNoTracking().SingleAsync(x => x.Id == voucher.Id));
        Assert.Equal(0, savedVoucher.ReserveQuantity);
        Assert.Equal(0, savedVoucher.UsedCount);
    }

    [Fact]
    public async Task Partial_return_with_kept_items_consumes_the_order_level_voucher()
    {
        var promotion = await AddPromotionAsync();
        var order = await AddOrderAsync((1, 1), (3, 1));

        await ReserveAsync(order, OrderPromotion(promotion.Id));

        await SettleAsync(order.Id, items =>
        {
            items[0].ReturnedQuantity = 1;
            items[0].ReceiptStatus = OrderItemReceiptStatus.Returned;
            items[1].ReceiptStatus = OrderItemReceiptStatus.AutoConfirmed;
        });

        Assert.Equal(PromotionUsageStatus.Consumed,
            (await ReadAsync(c => c.PromotionUsageReservations.AsNoTracking().SingleAsync(x => x.OrderId == order.Id))).Status);
    }

    [Fact]
    public async Task Item_level_promotion_only_covers_its_own_item()
    {
        var promotion = await AddPromotionAsync();
        var order = await AddOrderAsync((1, 1), (3, 1));

        await ReserveAsync(order, ItemPromotion(3, promotion.Id));

        // Variant 1 is still in its window, but the promotion only covers variant 3
        await SettleAsync(order.Id, items =>
        {
            items[0].ReceiptStatus = OrderItemReceiptStatus.Delivered;
            items[1].ReceiptStatus = OrderItemReceiptStatus.Confirmed;
        });

        Assert.Equal(PromotionUsageStatus.Consumed,
            (await ReadAsync(c => c.PromotionUsageReservations.AsNoTracking().SingleAsync(x => x.OrderId == order.Id))).Status);
    }

    [Fact]
    public async Task Usage_changes_must_run_inside_a_transaction()
    {
        using var scope = NewScope();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            scope.Service.ReleaseAllAsync(1, "x"));
    }
}
