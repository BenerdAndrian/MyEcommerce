using backend.Tests.Infrastructure;
using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace backend.Tests.Inventory;

// F&B 3a (design/food-step3.md LT0–LT8): lô + hạn sử dụng là module tùy chọn sau công tắc shop. Tắt → kho như cũ (không bảng lô);
// bật + sản phẩm theo hạn → nhập bắt buộc hạn, xuất FEFO bỏ lô hết hạn, giữ hàng không tính hàng hết hạn, hủy lấy lô hết hạn trước,
// trả về đúng lô, nấu mẻ hạn = giờ nấu + thời gian dùng, tồn có trước khi bật → lô chưa rõ hạn (Σ lô = OnHand).
public partial class StockLotTests
{
    private static async Task<int> LotStaffAsync(AppHarness app, string name, params int[] warehouses)
    {
        var id = await TestUsers.AddStaffAsync(app, name, "Warehouse");
        await using var db = app.CreateDbContext();
        db.AddRange(warehouses.Select(warehouse => new UserWarehouse { UserId = id, WarehouseId = warehouse, CreatedAt = DateTime.UtcNow }));
        await db.SaveChangesAsync();
        return id;
    }
    private const int Warehouse = 1;

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = new(2031, 1, 10, 3, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private static IInventoryService Inventory(IServiceProvider sp) => sp.GetRequiredService<IInventoryService>();

    private static async Task<(AppHarness App, Clock Clock, int ProductId, int Variant)> StartAsync(bool lotsOn, int initial = 0)
    {
        var clock = new Clock();
        var app = AppHarness.WithServices(null, s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        app.ActAs(1, "Admin");
        var product = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto
        {
            ProductName = "Sữa tươi", Description = "lô", CategoryID = 1, ProductType = ProductType.Ingredient, Price = 0, Sku = "NL-SUA-LO",
            InitialStocks = initial > 0 ? [new InitialStockDto { WarehouseId = Warehouse, Quantity = initial, UnitCost = 1_000 }] : []
        }));
        await using var db = app.CreateDbContext();
        if (lotsOn)
            db.Set<BusinessSetting>().Add(new() { Key = BusinessSettingKeys.InventoryLotTrackingEnabled, Value = "1", UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        await app.RunAsync(sp => sp.GetRequiredService<IStockLotService>().SetProductAsync(product.ProductID, new StockLotProductDto { TracksExpiry = true, ShelfLifeMinutes = 240 }));
        return (app, clock, product.ProductID, product.DefaultVariantId!.Value);
    }

    private static Task ReceiveAsync(AppHarness app, int variant, int quantity, DateTime? expiresAt) =>
        app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto
        {
            ProductVariantID = variant, WarehouseID = Warehouse, ReceivedProductQuantity = quantity, SourceType = InventorySourceType.Other,
            Note = "Nhập thử", UnitCost = 1_000, ExpiresAt = expiresAt
        }));

    // Giữ + xuất bán trong một transaction (như luồng đơn)
    private static Task SellAsync(AppHarness app, int variant, int quantity, int? orderId = null) =>
        app.RunAsync(async sp =>
        {
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginTransactionAsync();
            await Inventory(sp).ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = variant, WarehouseID = Warehouse, ReservedProductQuantity = quantity });
            await Inventory(sp).SaleStockAsync(new SaleInventoryDto { ProductVariantID = variant, WarehouseID = Warehouse, SaleProductQuantity = quantity, OrderId = orderId });
            await uow.SaveChangesAsync();
            await uow.CommitTransactionAsync();
            return 0;
        });

    private static async Task<List<(DateTime? Expires, int Remaining)>> LotsAsync(AppHarness app, int variant)
    {
        await using var db = app.CreateDbContext();
        return (await db.Set<StockLot>().Where(x => x.ProductVariantId == variant && x.WarehouseId == Warehouse).OrderBy(x => x.Id)
            .Select(x => new { x.ExpiresAt, x.Remaining }).ToListAsync()).Select(x => (x.ExpiresAt, x.Remaining)).ToList();
    }

    private static async Task<int> OnHandAsync(AppHarness app, int variant)
    {
        await using var db = app.CreateDbContext();
        return await db.Stocks.Where(x => x.ProductVariantID == variant && x.WarehouseID == Warehouse).Select(x => x.OnHand).SingleAsync();
    }

    [Fact]
    public async Task Switch_off_keeps_the_core_inventory_unchanged_and_writes_no_lots()
    {
        var (app, _, _, variant) = await StartAsync(lotsOn: false);
        await using var _ = app;
        await ReceiveAsync(app, variant, 5, expiresAt: null);              // không hỏi hạn
        await SellAsync(app, variant, 2);
        Assert.Equal(3, await OnHandAsync(app, variant));
        Assert.Empty(await LotsAsync(app, variant));
    }

    [Fact]
    public async Task Receipts_need_an_expiry_issues_follow_FEFO_and_expired_lots_are_neither_reserved_nor_sold_but_written_off_first()
    {
        var (app, clock, _, variant) = await StartAsync(lotsOn: true);
        await using var _ = app;
        var now = clock.Current.UtcDateTime;
        await Assert.ThrowsAsync<BadRequestException>(() => ReceiveAsync(app, variant, 5, expiresAt: null));
        await Assert.ThrowsAsync<BadRequestException>(() => ReceiveAsync(app, variant, 5, now.AddDays(-1)));
        await ReceiveAsync(app, variant, 5, now.AddDays(5));
        await ReceiveAsync(app, variant, 4, now.AddDays(2));
        await SellAsync(app, variant, 6);                                   // lô hạn sớm (4) hết trước, rồi 2 từ lô sau
        Assert.Equal([(now.AddDays(5), 3), (now.AddDays(2), 0)], await LotsAsync(app, variant));

        await ReceiveAsync(app, variant, 2, now.AddDays(1));
        clock.Current = clock.Current.AddDays(1).AddHours(1);              // lô 2 cái đã hết hạn
        await Assert.ThrowsAsync<ConflictException>(() => SellAsync(app, variant, 4));   // chỉ 3 còn hạn
        await SellAsync(app, variant, 3);
        Assert.Equal(2, await OnHandAsync(app, variant));
        // Hủy hàng: lấy lô hết hạn trước
        await app.RunAsync(async sp =>
        {
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginTransactionAsync();
            await Inventory(sp).AdjustStockAsync(new AdjustInventoryDto { ProductVariantID = variant, WarehouseID = Warehouse, AdjustProductQuantity = -2, Reason = "Hủy hàng hết hạn" });
            await uow.CommitTransactionAsync();
            return 0;
        });
        Assert.All(await LotsAsync(app, variant), x => Assert.Equal(0, x.Remaining));
        await using var db = app.CreateDbContext();
        Assert.Equal(await OnHandAsync(app, variant), await db.Set<StockLot>().Where(x => x.ProductVariantId == variant).SumAsync(x => x.Remaining));
    }

    [Fact]
    public async Task Stock_from_before_enabling_becomes_an_unknown_lot_used_after_dated_ones_and_returns_go_back_to_the_lot_sold()
    {
        var (app, clock, _, variant) = await StartAsync(lotsOn: true, initial: 3);   // tồn đầu trước khi bật theo hạn
        await using var _ = app;
        var now = clock.Current.UtcDateTime;
        await ReceiveAsync(app, variant, 2, now.AddDays(3));
        Assert.Equal([(null, 3), (now.AddDays(3), 2)], await LotsAsync(app, variant));    // tự bù lô chưa rõ hạn
        int orderId;
        await using (var db = app.CreateDbContext())
            orderId = await db.Orders.Select(x => x.Id).FirstAsync();
        await SellAsync(app, variant, 2, orderId);                                    // lô có hạn trước, lô chưa rõ hạn sau
        Assert.Equal([(null, 3), (now.AddDays(3), 0)], await LotsAsync(app, variant));
        await app.RunAsync(async sp =>
        {
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginTransactionAsync();
            await Inventory(sp).RestockReturnedAsync(variant, Warehouse, 1, "Khách trả", orderId);
            await uow.SaveChangesAsync();
            await uow.CommitTransactionAsync();
            return 0;
        });
        Assert.Equal([(null, 3), (now.AddDays(3), 1)], await LotsAsync(app, variant));    // về đúng lô đã bán
    }

    [Fact]
    public void Fefo_rules_order_fresh_lots_by_expiry_with_unknown_last_and_expired_only_for_write_offs()
    {
        var now = new DateTime(2031, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var lots = new List<StockLot>
        {
            new() { Id = 1, ExpiresAt = null, Remaining = 5 },
            new() { Id = 2, ExpiresAt = now.AddDays(3), Remaining = 2 },
            new() { Id = 3, ExpiresAt = now.AddDays(-1), Remaining = 4 },
            new() { Id = 4, ExpiresAt = now.AddDays(1), Remaining = 1 }
        };
        Assert.Equal([4, 2, 1], StockLotRules.PickOrder(lots, now, expiredFirst: false).Select(x => x.Id));
        Assert.Equal([3, 4, 2, 1], StockLotRules.PickOrder(lots, now, expiredFirst: true).Select(x => x.Id));
        Assert.Null(StockLotRules.Allocate(StockLotRules.PickOrder(lots, now, false), 9));
        Assert.Equal(8, StockLotRules.Usable(lots, now));
    }

    // 3a-2 LT9: lô sắp hết hạn (≤ 3 ngày) / đã hết hạn báo một lần mỗi loại; LT5: đổi hạn có lý do → dùng / bán lại được, giữ hạn gốc
    [Fact]
    public async Task Expiry_alerts_fire_once_per_kind_and_a_reasoned_expiry_change_makes_a_lot_usable_again()
    {
        var (app, clock, _, variant) = await StartAsync(lotsOn: true);
        await using var _ = app;
        var now = clock.Current.UtcDateTime;
        await ReceiveAsync(app, variant, 2, now.AddDays(2));
        await ReceiveAsync(app, variant, 3, now.AddDays(10));
        await using (var db = app.CreateDbContext())
        {
            db.Set<BusinessSetting>().Add(new() { Key = BusinessSettingKeys.InventoryLowStockAlertsEnabled, Value = "1", UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        Task<int> Check() => app.RunAsync(sp => sp.GetRequiredService<IStockLotAlertService>().CheckAsync());
        Assert.Equal(1, await Check());                     // lô 2 ngày: sắp hết hạn
        Assert.Equal(0, await Check());                     // không báo lại
        clock.Current = clock.Current.AddDays(2).AddMinutes(1);
        Assert.Equal(1, await Check());                     // cùng lô: đã hết hạn
        await Assert.ThrowsAsync<ConflictException>(() => SellAsync(app, variant, 4));

        int lotId;
        await using (var db = app.CreateDbContext())
            lotId = await db.Set<StockLot>().Where(x => x.ProductVariantId == variant && x.Quantity == 2).Select(x => x.Id).SingleAsync();
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IStockLotAlertService>()
            .ChangeExpiryAsync(lotId, new ChangeStockLotExpiryDto { ExpiresAt = clock.Current.UtcDateTime.AddDays(1), Reason = " " })));
        await app.RunAsync(sp => sp.GetRequiredService<IStockLotAlertService>()
            .ChangeExpiryAsync(lotId, new ChangeStockLotExpiryDto { ExpiresAt = clock.Current.UtcDateTime.AddDays(1), Reason = "NCC xác nhận in sai hạn" }));
        await SellAsync(app, variant, 4);
        await using (var db = app.CreateDbContext())
        {
            var lot = await db.Set<StockLot>().SingleAsync(x => x.Id == lotId);
            Assert.Equal((now.AddDays(2), "NCC xác nhận in sai hạn", (DateTime?)null), (lot.OriginalExpiresAt, lot.ExpiryChangeReason, lot.ExpiredAlertedAt));
        }
    }

    // LT2: bán thành phẩm nấu mẻ → lô hạn = giờ nấu + thời gian dùng của sản phẩm (trà pha 4 giờ)
    [Fact]
    public async Task Produced_lots_expire_after_the_products_shelf_life()
    {
        var clock = new Clock();
        await using var app = AppHarness.WithServices(null, s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        app.ActAs(1, "Admin");
        async Task<(int Product, int Variant)> Product(string sku, int onHand)
        {
            var p = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto
            {
                ProductName = "SP " + sku, Description = "3a-2", CategoryID = 1, ProductType = ProductType.Ingredient, Price = 0, Sku = sku,
                InitialStocks = onHand > 0 ? [new InitialStockDto { WarehouseId = Warehouse, Quantity = onHand, UnitCost = 100 }] : []
            }));
            return (p.ProductID, p.DefaultVariantId!.Value);
        }
        var (_, bags) = await Product("LO-TUI", 40);
        var (teaProduct, tea) = await Product("LO-TRA", 0);
        await app.RunAsync(sp => sp.GetRequiredService<IStockProductionService>().SetRecipeAsync(tea, new ProductionRecipeUpsertDto
        {
            BatchYield = 1_000, Lines = [new() { InputVariantId = bags, Quantity = 10 }]
        }));
        await using (var db = app.CreateDbContext())
        {
            db.Set<BusinessSetting>().Add(new() { Key = BusinessSettingKeys.InventoryLotTrackingEnabled, Value = "1", UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        await app.RunAsync(sp => sp.GetRequiredService<IStockLotService>().SetProductAsync(teaProduct, new StockLotProductDto { TracksExpiry = true, ShelfLifeMinutes = 240 }));
        await app.RunAsync(sp => sp.GetRequiredService<IStockProductionService>().ProduceAsync(Warehouse, new ProduceDto { IdempotencyKey = "lo-1", OutputVariantId = tea }));
        Assert.Equal([(clock.Current.UtcDateTime.AddMinutes(240), 1_000)], await LotsAsync(app, tea));
        Assert.Empty(await LotsAsync(app, bags));          // túi lọc không theo hạn → không có lô
    }

    [Fact]
    public async Task Already_alerted_lots_do_not_starve_the_batch_and_alerts_respect_switches_scope_and_preferences()
    {
        var (app, clock, product, variant) = await StartAsync(true);
        await using var _ = app;
        var receiver = await LotStaffAsync(app, "expiry_receiver", 1);
        var muted = await LotStaffAsync(app, "expiry_muted", 1);
        var other = await LotStaffAsync(app, "expiry_other", 2);
        app.ActAs(1, "Admin");
        await using (var db = app.CreateDbContext())
        {
            db.Add(new LowStockAlertPreference { UserId = muted, Enabled = false });
            db.AddRange(Enumerable.Range(0, 1000).Select(i => new StockLot { WarehouseId = Warehouse, ProductVariantId = variant,
                Quantity = 1, Remaining = 1, ReceivedAt = clock.Current.UtcDateTime, ExpiresAt = clock.Current.UtcDateTime.AddDays(4), ExpiryAlertedAt = clock.Current.UtcDateTime }));
            db.Add(new Stock { WarehouseID = Warehouse, ProductVariantID = variant, OnHand = 1000 });
            await db.SaveChangesAsync();
        }
        await ReceiveAsync(app, variant, 1, clock.Current.UtcDateTime.AddDays(4));
        Task Setting(string key, int value) => app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(key, value, "test"));
        Task<int> Check() => app.RunAsync(sp => sp.GetRequiredService<IStockLotAlertService>().CheckAsync());
        await Setting(BusinessSettingKeys.InventoryExpiryAlertDays, 7);
        await Setting(BusinessSettingKeys.InventoryLotTrackingEnabled, 0); Assert.Equal(0, await Check());
        await Setting(BusinessSettingKeys.InventoryLotTrackingEnabled, 1);
        await app.RunAsync(sp => sp.GetRequiredService<IStockLotService>().SetProductAsync(product, new() { TracksExpiry = false }));
        Assert.Equal(0, await Check());
        await app.RunAsync(sp => sp.GetRequiredService<IStockLotService>().SetProductAsync(product, new() { TracksExpiry = true }));
        await Setting(BusinessSettingKeys.InventoryLowStockAlertsEnabled, 0); Assert.Equal(0, await Check());
        await Setting(BusinessSettingKeys.InventoryLowStockAlertsEnabled, 1);
        Assert.Equal(1, await Check()); Assert.Equal(0, await Check());
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using var verify = app.CreateDbContext();
        var notices = await verify.Set<UserNotification>().Include(x => x.Notification)
            .Where(x => x.Notification.NotificationType == NotificationTypes.StockLotsExpiryAlert).ToListAsync();
        var notice = Assert.Single(notices, x => x.UserId == receiver);
        Assert.Contains("expiringWithinDays=7", notice.Notification.Data);
        Assert.DoesNotContain(notices, x => x.UserId == muted || x.UserId == other);
    }

    [Fact]
    public async Task Expiry_changes_are_scoped_audited_replayed_and_reject_issues_using_a_stale_expiry()
    {
        var (app, clock, _, variant) = await StartAsync(true, initial: 3);
        await using var _ = app;
        await ReceiveAsync(app, variant, 1, clock.Current.UtcDateTime.AddDays(2));
        int lotId;
        await using (var db = app.CreateDbContext()) lotId = await db.Set<StockLot>().Where(x => x.ProductVariantId == variant && x.ExpiresAt == null).Select(x => x.Id).SingleAsync();
        Task<StockLotDto> Change(DateTime expiry, string reason) => app.RunAsync(sp => sp.GetRequiredService<IStockLotAlertService>()
            .ChangeExpiryAsync(lotId, new() { ExpiresAt = expiry, Reason = reason }));
        var allowed = await LotStaffAsync(app, "expiry_editor", 1);
        var forbidden = await LotStaffAsync(app, "expiry_no_scope", 2);
        app.ActAs(forbidden, "Warehouse");
        await Assert.ThrowsAsync<ForbiddenException>(() => Change(clock.Current.UtcDateTime.AddDays(3), "x"));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => sp.GetRequiredService<IStockLotAlertService>().HistoryAsync(lotId)));
        app.ActAs(allowed, "Warehouse");
        await Assert.ThrowsAsync<BadRequestException>(() => Change(default, "Thiếu hạn"));
        await Assert.ThrowsAsync<BadRequestException>(() => Change(clock.Current.UtcDateTime, new string('x', 501)));
        await Change(clock.Current.UtcDateTime.AddDays(3), "Bổ sung hạn chưa rõ");
        await using var staleDb = app.CreateDbContext();
        var stale = await staleDb.Set<StockLot>().SingleAsync(x => x.Id == lotId);
        clock.Current = clock.Current.AddMinutes(1);
        var edited = await app.RunAsync(async sp =>
        {
            // Lệnh đổi hạn đã đọc flags=null, sau đó worker khác vừa đánh dấu sắp hết hạn.
            await sp.GetRequiredService<StoreDbContext>().Set<StockLot>().SingleAsync(x => x.Id == lotId);
            await using (var writer = app.CreateDbContext())
                await writer.Set<StockLot>().Where(x => x.Id == lotId)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiryAlertedAt, clock.Current.UtcDateTime));
            return await sp.GetRequiredService<IStockLotAlertService>().ChangeExpiryAsync(lotId,
                new() { ExpiresAt = clock.Current.UtcDateTime.AddDays(5), Reason = "NCC xác nhận lại" });
        });
        Assert.Null(edited.OriginalExpiresAt);
        Assert.Equal(allowed, edited.ExpiryChangedByUserId);
        await using (var verify = app.CreateDbContext())
            Assert.Null(await verify.Set<StockLot>().Where(x => x.Id == lotId).Select(x => x.ExpiryAlertedAt).SingleAsync());
        await Change(edited.ExpiresAt!.Value, "Gửi lại cùng hạn");
        var history = await app.RunAsync(sp => sp.GetRequiredService<IStockLotAlertService>().HistoryAsync(lotId));
        Assert.Equal(2, history.Count);
        Assert.Null(history[1].PreviousExpiresAt);
        Assert.Equal(history[1].ExpiresAt, history[0].PreviousExpiresAt);
        stale.Remaining--;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staleDb.SaveChangesAsync());
    }

    [Fact]
    public async Task Partial_transfer_receipts_carry_each_source_lot_expiry_without_reusing_received_quantities()
    {
        var (app, clock, _, variant) = await StartAsync(true);
        await using var _ = app;
        var early = clock.Current.UtcDateTime.AddDays(2); var late = early.AddDays(4);
        await ReceiveAsync(app, variant, 2, early); await ReceiveAsync(app, variant, 3, late);
        var staff = await LotStaffAsync(app, "expiry_transfer", 1, 2);
        app.ActAs(1, "Admin");
        var transfer = await app.RunAsync(sp => sp.GetRequiredService<IStockTransferService>().CreateAsync(new()
        { FromWarehouseId = 1, ToWarehouseId = 2, Reason = "Chuyển lô", Lines = [new() { ProductVariantId = variant, Quantity = 4 }] }));
        await app.RunAsync(sp => sp.GetRequiredService<IStockTransferService>().ApproveAsync(transfer.TransferId, new()));
        app.ActAs(staff, "Warehouse");
        await app.RunAsync(sp => sp.GetRequiredService<IStockTransferService>().ShipAsync(transfer.TransferId, new()));
        foreach (var quantity in new[] { 1, 3 })
            await app.RunAsync(sp => sp.GetRequiredService<IStockTransferService>().ReceiveAsync(transfer.TransferId,
                new() { Final = quantity == 3, Lines = [new() { ProductVariantId = variant, Quantity = quantity }] }));
        await using var db = app.CreateDbContext();
        var received = await db.Set<StockLot>().Where(x => x.WarehouseId == 2 && x.ProductVariantId == variant).OrderBy(x => x.Id).ToListAsync();
        Assert.Equal([(early, 1), (early, 1), (late, 2)], received.Select(x => (x.ExpiresAt!.Value, x.Remaining)));
        Assert.All(received, x => Assert.NotNull(x.SourceLotId));
        Assert.Equal(4, await db.Stocks.Where(x => x.WarehouseID == 2 && x.ProductVariantID == variant).Select(x => x.OnHand).SingleAsync());
        Assert.Equal([(early, 0), (late, 1)], await LotsAsync(app, variant));
    }

    [Fact]
    public async Task Conversion_carries_the_earliest_issued_expiry_into_the_target_lot()
    {
        var (app, clock, _, source) = await StartAsync(true);
        await using var _ = app;
        var target = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto
        { ProductName = "Sữa đóng chai", Description = "đổi lô", CategoryID = 1, ProductType = ProductType.Ingredient, Price = 0, Sku = "LO-DOI" }));
        await app.RunAsync(sp => sp.GetRequiredService<IStockLotService>().SetProductAsync(target.ProductID, new() { TracksExpiry = true }));
        var early = clock.Current.UtcDateTime.AddDays(2); var late = early.AddDays(5);
        await ReceiveAsync(app, source, 2, early); await ReceiveAsync(app, source, 3, late);
        await app.RunAsync(sp => sp.GetRequiredService<IStockConversionService>().ConvertAsync(new()
        { WarehouseId = Warehouse, FromVariantId = source, ToVariantId = target.DefaultVariantId!.Value, Quantity = 4, Reason = "Chia chai" }));
        Assert.Equal([(early, 4)], await LotsAsync(app, target.DefaultVariantId!.Value));
        Assert.Equal([(early, 0), (late, 1)], await LotsAsync(app, source));
    }
}
