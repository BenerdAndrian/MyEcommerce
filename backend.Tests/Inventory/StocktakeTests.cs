using backend.Tests.Infrastructure;
using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace backend.Tests.Inventory;

// F&B 3b (design/food-step3.md KK1–KK6, KK8): phiếu kiểm kê dùng được không cần lô. Đếm mù, sổ chụp lúc nhập số đếm (vẫn bán trong lúc đếm),
// duyệt ghi chênh lệch vào tồn hiện tại theo giá vốn bình quân, vượt ngưỡng → chỉ Admin, phiếu đã duyệt / không duyệt thì đóng.
public partial class StocktakeTests
{
    private const int Warehouse = 1;
    private const int AdminId = 1;

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = new(2031, 2, 10, 3, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private static IStocktakeService Service(IServiceProvider sp) => sp.GetRequiredService<IStocktakeService>();

    private static async Task<int> StaffAsync(AppHarness app, string name)
    {
        var id = await TestUsers.AddStaffAsync(app, name, "Warehouse");
        await using var db = app.CreateDbContext();
        db.Add(new UserWarehouse { UserId = id, WarehouseId = Warehouse, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return id;
    }

    private static async Task<int> ProductAsync(AppHarness app, string sku, int initial, decimal cost = 1_000) =>
        (await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto
        {
            ProductName = "NL " + sku, Description = "kiểm kê", CategoryID = 1, ProductType = ProductType.Ingredient, Price = 0, Sku = sku,
            InitialStocks = initial > 0 ? [new InitialStockDto { WarehouseId = Warehouse, Quantity = initial, UnitCost = cost }] : []
        }))).DefaultVariantId!.Value;

    private static Task<StocktakeDto> CreateAsync(AppHarness app, string key, params int[] variants) =>
        app.RunAsync(sp => Service(sp).CreateAsync(new CreateStocktakeDto { WarehouseId = Warehouse, ProductVariantIds = [.. variants], IdempotencyKey = key }));

    private static Task<StocktakeDto> CountAsync(AppHarness app, int id, params (int Variant, int Qty)[] counts) =>
        app.RunAsync(sp => Service(sp).RecordCountsAsync(id, new RecordStocktakeCountsDto
        {
            Lines = counts.Select(x => new StocktakeCountDto { ProductVariantId = x.Variant, CountedQuantity = x.Qty }).ToList()
        }));

    private static Task SellAsync(AppHarness app, int variant, int quantity) =>
        app.RunAsync(async sp =>
        {
            var uow = sp.GetRequiredService<IUnitOfWork>();
            var inventory = sp.GetRequiredService<IInventoryService>();
            await uow.BeginTransactionAsync();
            await inventory.ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = variant, WarehouseID = Warehouse, ReservedProductQuantity = quantity });
            await inventory.SaleStockAsync(new SaleInventoryDto { ProductVariantID = variant, WarehouseID = Warehouse, SaleProductQuantity = quantity });
            await uow.SaveChangesAsync();
            await uow.CommitTransactionAsync();
            return 0;
        });

    private static async Task<int> OnHandAsync(AppHarness app, int variant)
    {
        await using var db = app.CreateDbContext();
        return await db.Stocks.Where(x => x.ProductVariantID == variant && x.WarehouseID == Warehouse).Select(x => x.OnHand).SingleAsync();
    }

    [Fact]
    public void Rules_value_shortage_and_surplus_without_netting_and_zero_threshold_never_needs_admin()
    {
        Assert.Equal(-2, StocktakeRules.Variance(8, 10));
        Assert.Null(StocktakeRules.Variance(null, 10));
        Assert.Equal(5_000m, StocktakeRules.VarianceValue([(-2, 1_000m), (3, 1_000m), (null, 9_999m), (4, null)]));
        Assert.False(StocktakeRules.RequiresAdmin(5_000m, 0));
        Assert.True(StocktakeRules.RequiresAdmin(5_001m, 5_000m));
        Assert.NotNull(StocktakeRules.ValidateCounts([new StocktakeCountDto { ProductVariantId = 1, CountedQuantity = -1 }]));
        Assert.Equal("KK000042", StocktakeRules.Code(42));
    }

    [Fact]
    public async Task Blind_count_snapshots_the_book_per_line_and_approval_posts_only_the_variance_onto_current_stock()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        var flour = await ProductAsync(app, "NL-BOT-KK", 10);
        var sugar = await ProductAsync(app, "NL-DUONG-KK", 6);
        var staff = await StaffAsync(app, "kk_staff");

        app.ActAs(staff, "Warehouse");
        var sheet = await CreateAsync(app, "kk-1", flour, sugar);
        Assert.Equal(sheet.StocktakeId, (await CreateAsync(app, "kk-1", flour, sugar)).StocktakeId);           // gửi lại cùng khóa
        await Assert.ThrowsAsync<ConflictException>(() => CreateAsync(app, "kk-other", flour));                // hàng đang ở phiếu mở khác

        var counting = await CountAsync(app, sheet.StocktakeId, (flour, 8));                                   // sổ 10 lúc đếm
        Assert.All(counting.Lines, x => Assert.Null(x.BookQuantity));                                           // KK2 đếm mù
        Assert.Null(counting.VarianceValue);
        await SellAsync(app, flour, 3);                                                                         // KK3 quán vẫn bán: còn 7
        await CountAsync(app, sheet.StocktakeId, (sugar, 6));                                                   // khớp
        var submitted = await app.RunAsync(sp => Service(sp).SubmitAsync(sheet.StocktakeId));
        Assert.Equal((StocktakeStatus.Submitted, 2_000m, false), (submitted.Status, submitted.VarianceValue!.Value, submitted.RequiresAdmin));
        Assert.Equal((10, -2), (submitted.Lines.Single(x => x.ProductVariantId == flour).BookQuantity!.Value, submitted.Lines.Single(x => x.ProductVariantId == flour).Variance!.Value));
        await Assert.ThrowsAsync<ConflictException>(() => CountAsync(app, sheet.StocktakeId, (flour, 9)));     // đã nộp: không sửa số

        var approved = await app.RunAsync(sp => Service(sp).ApproveAsync(sheet.StocktakeId, new ApproveStocktakeDto()));
        Assert.Equal((StocktakeStatus.Approved, 2_000m, 0m), (approved.Status, approved.LossValue, approved.GainValue));
        Assert.Equal(5, await OnHandAsync(app, flour));                                                         // 7 hiện tại − 2 thiếu
        Assert.Equal(6, await OnHandAsync(app, sugar));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Service(sp).ApproveAsync(sheet.StocktakeId, new ApproveStocktakeDto())));   // KK8
        await using (var db = app.CreateDbContext())
        {
            var entries = await db.Set<InventoryTransaction>().Where(x => x.StocktakeId == sheet.StocktakeId).ToListAsync();
            var entry = Assert.Single(entries);
            Assert.Equal((InventoryTransactionType.StocktakeOut, 2, 1_000m), (entry.Type, entry.Quantity, entry.UnitCost!.Value));
            Assert.False(await db.Set<StocktakeLine>().AnyAsync(x => x.StocktakeId == sheet.StocktakeId && x.IsOpen));
        }
        // Đóng phiếu → hàng đếm được lại bằng phiếu mới; báo cáo hao hụt có dòng thiếu
        await CreateAsync(app, "kk-2", flour);
        var report = await app.RunAsync(sp => Service(sp).VarianceReportAsync(Warehouse, null, null));
        var row = Assert.Single(report);
        Assert.Equal((flour, 2, 2_000m, 2_000m), (row.ProductVariantId, row.LossQuantity, row.LossValue, row.NetLossValue));
    }

    [Fact]
    public async Task Variance_over_the_threshold_needs_admin_rejection_posts_nothing_and_shortage_below_reserved_rolls_back()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        var milk = await ProductAsync(app, "NL-SUA-KK", 20, cost: 5_000);
        var staff = await StaffAsync(app, "kk_staff2");
        var reviewer = await StaffAsync(app, "kk_reviewer");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.InventoryStocktakeAdminApprovalAmount, 20_000, "test"));

        app.ActAs(staff, "Warehouse");
        var sheet = await CreateAsync(app, "kk-big", milk);
        await CountAsync(app, sheet.StocktakeId, (milk, 15));                                                   // thiếu 5 × 5.000 = 25.000
        var submitted = await app.RunAsync(sp => Service(sp).SubmitAsync(sheet.StocktakeId));
        Assert.Equal((25_000m, 20_000m, true), (submitted.VarianceValue!.Value, submitted.ApprovalThreshold!.Value, submitted.RequiresAdmin));
        // Gửi "chờ duyệt" khi phiếu còn chờ (sự kiện cũ của phiếu đã quyết định thì bỏ)
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        app.ActAs(reviewer, "Warehouse");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Service(sp).ApproveAsync(sheet.StocktakeId, new ApproveStocktakeDto())));
        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Service(sp).RejectAsync(sheet.StocktakeId, new RejectStocktakeDto())));
        var rejected = await app.RunAsync(sp => Service(sp).RejectAsync(sheet.StocktakeId, new RejectStocktakeDto { Note = "Đếm thiếu kệ lạnh" }));
        Assert.Equal(StocktakeStatus.Rejected, rejected.Status);
        Assert.Equal(20, await OnHandAsync(app, milk));

        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using (var db = app.CreateDbContext())
        {
            var sent = await db.Set<UserNotification>().AsNoTracking().Include(x => x.Notification)
                .Where(x => x.Notification.NotificationType == NotificationTypes.StocktakeReviewPending || x.Notification.NotificationType == NotificationTypes.StocktakeReviewed)
                .Select(x => new { x.UserId, x.Notification.NotificationType, x.Notification.Message }).ToListAsync();
            Assert.Contains(sent, x => x.UserId == AdminId && x.NotificationType == NotificationTypes.StocktakeReviewPending);
            Assert.DoesNotContain(sent, x => x.UserId == reviewer && x.NotificationType == NotificationTypes.StocktakeReviewPending);
            Assert.Contains(sent, x => x.UserId == staff && x.NotificationType == NotificationTypes.StocktakeReviewed && x.Message.Contains("Đếm thiếu kệ lạnh"));
        }

        // Đếm lại: thiếu 5 nhưng 18 đang giữ cho đơn → duyệt bị 409, phiếu vẫn chờ duyệt, tồn không đổi
        await app.RunAsync(async sp =>
        {
            await sp.GetRequiredService<IInventoryService>().ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = milk, WarehouseID = Warehouse, ReservedProductQuantity = 18 });
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
        app.ActAs(staff, "Warehouse");
        var recount = await CreateAsync(app, "kk-recount", milk);
        await CountAsync(app, recount.StocktakeId, (milk, 15));
        await app.RunAsync(sp => Service(sp).SubmitAsync(recount.StocktakeId));
        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Service(sp).ApproveAsync(recount.StocktakeId, new ApproveStocktakeDto())));
        Assert.Equal(StocktakeStatus.Submitted, (await app.RunAsync(sp => Service(sp).GetAsync(recount.StocktakeId))).Status);
        Assert.Equal(20, await OnHandAsync(app, milk));
    }

    [Fact]
    public async Task With_lots_on_surplus_needs_an_expiry_and_shortage_takes_expired_lots_first()
    {
        var clock = new Clock();
        await using var app = AppHarness.WithServices(null, s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        app.ActAs(AdminId, "Admin");
        var cream = await ProductAsync(app, "NL-KEM-KK", 0);
        var productId = await app.RunAsync(async sp => (await sp.GetRequiredService<IProductVariantRepository>().GetByIdAsync(cream))!.ProductID);
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.InventoryLotTrackingEnabled, 1, "test"));
        await app.RunAsync(sp => sp.GetRequiredService<IStockLotService>().SetProductAsync(productId, new StockLotProductDto { TracksExpiry = true }));
        var now = clock.Current.UtcDateTime;
        foreach (var (qty, days) in new[] { (3, 1), (5, 10) })
            await app.RunAsync(sp => sp.GetRequiredService<IInventoryService>().ReceiveStockAsync(new ReceiveInventoryDto
            {
                ProductVariantID = cream, WarehouseID = Warehouse, ReceivedProductQuantity = qty, SourceType = InventorySourceType.Other,
                Note = "Nhập thử", UnitCost = 2_000, ExpiresAt = now.AddDays(days)
            }));
        clock.Current = clock.Current.AddDays(2);                                                               // lô 3 hộp đã hết hạn

        // Thiếu 2 → lấy lô hết hạn trước
        var shortSheet = await CreateAsync(app, "kk-lot-short", cream);
        await CountAsync(app, shortSheet.StocktakeId, (cream, 6));
        await app.RunAsync(sp => Service(sp).SubmitAsync(shortSheet.StocktakeId));
        await app.RunAsync(sp => Service(sp).ApproveAsync(shortSheet.StocktakeId, new ApproveStocktakeDto()));
        await using (var db = app.CreateDbContext())
            Assert.Equal([(now.AddDays(1), 1), (now.AddDays(10), 5)], (await db.Set<StockLot>().Where(x => x.ProductVariantId == cream && x.Remaining > 0)
                .OrderBy(x => x.ExpiresAt).Select(x => new { x.ExpiresAt, x.Remaining }).ToListAsync()).Select(x => (x.ExpiresAt!.Value, x.Remaining)).ToList());

        // Thừa 2 → cần hạn (người duyệt nhập) → lô mới mang hạn đó
        var surplusSheet = await CreateAsync(app, "kk-lot-surplus", cream);
        var counting = await CountAsync(app, surplusSheet.StocktakeId, (cream, 8));
        Assert.True(counting.Lines.Single().TracksExpiry);
        await app.RunAsync(sp => Service(sp).SubmitAsync(surplusSheet.StocktakeId));
        var error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Service(sp).ApproveAsync(surplusSheet.StocktakeId, new ApproveStocktakeDto())));
        Assert.Contains("NL-KEM-KK", error.Message);
        var expiry = clock.Current.UtcDateTime.AddDays(4);
        var approved = await app.RunAsync(sp => Service(sp).ApproveAsync(surplusSheet.StocktakeId, new ApproveStocktakeDto
        {
            SurplusExpiries = [new StocktakeSurplusExpiryDto { ProductVariantId = cream, ExpiresAt = expiry }]
        }));
        Assert.Equal((StocktakeStatus.Approved, 4_000m), (approved.Status, approved.GainValue));
        Assert.Equal(8, await OnHandAsync(app, cream));
        await using (var db = app.CreateDbContext())
            Assert.Equal(2, await db.Set<StockLot>().Where(x => x.ProductVariantId == cream && x.ExpiresAt == expiry).Select(x => x.Remaining).SingleAsync());
    }

    // 3b-2 (KK1 "theo lô nếu theo hạn"): đếm từng lô (đếm mù: chỉ thấy hạn), lô mới tìm thấy mang hạn, duyệt ghi đúng lô; chỉ chuyển giữa lô
    // (tổng không lệch) vẫn ghi; bán giữa lúc đếm và lúc duyệt → phần lô đã vơi lấy theo luật chung, tồn cuối đúng thực tế
    [Fact]
    public async Task Per_lot_count_posts_each_lot_handles_found_lots_moves_between_lots_and_sales_after_counting()
    {
        var clock = new Clock();
        await using var app = AppHarness.WithServices(null, s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        app.ActAs(AdminId, "Admin");
        var milk = await ProductAsync(app, "NL-SUA-LO-KK", 0);
        var plain = await ProductAsync(app, "NL-DUONG-LO-KK", 5);
        var productId = await app.RunAsync(async sp => (await sp.GetRequiredService<IProductVariantRepository>().GetByIdAsync(milk))!.ProductID);
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.InventoryLotTrackingEnabled, 1, "test"));
        await app.RunAsync(sp => sp.GetRequiredService<IStockLotService>().SetProductAsync(productId, new StockLotProductDto { TracksExpiry = true }));
        var now = clock.Current.UtcDateTime;
        foreach (var days in new[] { 5, 10 })
            await app.RunAsync(sp => sp.GetRequiredService<IInventoryService>().ReceiveStockAsync(new ReceiveInventoryDto
            {
                ProductVariantID = milk, WarehouseID = Warehouse, ReceivedProductQuantity = 5, SourceType = InventorySourceType.Other,
                Note = "Nhập thử", UnitCost = 1_000, ExpiresAt = now.AddDays(days)
            }));
        async Task<List<(DateTime? Expires, int Remaining)>> LotsAsync()
        {
            await using var db = app.CreateDbContext();
            return (await db.Set<StockLot>().Where(x => x.ProductVariantId == milk && x.Remaining > 0).OrderBy(x => x.ExpiresAt)
                .Select(x => new { x.ExpiresAt, x.Remaining }).ToListAsync()).Select(x => (x.ExpiresAt, x.Remaining)).ToList();
        }
        Task<StocktakeDto> CountLotsAsync(int sheetId, params (int? LotId, DateTime? Expires, int Qty)[] lots) =>
            app.RunAsync(sp => Service(sp).RecordCountsAsync(sheetId, new RecordStocktakeCountsDto
            {
                Lines = [new StocktakeCountDto { ProductVariantId = milk, Lots = lots.Select(x => new StocktakeLotCountInputDto { StockLotId = x.LotId, ExpiresAt = x.Expires, CountedQuantity = x.Qty }).ToList() }]
            }));
        async Task<StocktakeDto> ApproveAsync(int sheetId)
        {
            await app.RunAsync(sp => Service(sp).SubmitAsync(sheetId));
            return await app.RunAsync(sp => Service(sp).ApproveAsync(sheetId, new ApproveStocktakeDto()));
        }

        // 1. Đếm theo lô: A 3 (sổ 5), B 6 (sổ 5), lô mới C 2 → dòng 11, sổ 10
        var first = await CreateAsync(app, "kk-lot-1", milk);
        var countable = Assert.Single(first.Lines).CountableLots;
        Assert.Equal([now.AddDays(5), now.AddDays(10)], countable.Select(x => x.ExpiresAt!.Value).ToList());
        var (lotA, lotB) = (countable[0].StockLotId, countable[1].StockLotId);
        var counting = await CountLotsAsync(first.StocktakeId, (lotA, null, 3), (lotB, null, 6), (null, now.AddDays(20), 2));
        var line = Assert.Single(counting.Lines);
        Assert.Equal(11, line.CountedQuantity);
        Assert.All(line.Lots, x => Assert.Null(x.BookQuantity));                                     // đếm mù cả theo lô
        var approved = await ApproveAsync(first.StocktakeId);
        Assert.Equal([2, 1, -2], Assert.Single(approved.Lines).Lots.Select(x => x.Variance!.Value).OrderByDescending(x => x).ToList());
        Assert.Equal(11, await OnHandAsync(app, milk));
        Assert.Equal([(now.AddDays(5), 3), (now.AddDays(10), 6), (now.AddDays(20), 2)], await LotsAsync());

        // 2. Chỉ chuyển giữa lô (tổng 11 = sổ): A 2, B 7 → vẫn ghi lô, tồn không đổi
        var second = await CreateAsync(app, "kk-lot-2", milk);
        var lotC = Assert.Single(second.Lines).CountableLots.Single(x => x.ExpiresAt == now.AddDays(20)).StockLotId;
        await CountLotsAsync(second.StocktakeId, (lotA, null, 2), (lotB, null, 7), (lotC, null, 2));
        Assert.Equal(0, Assert.Single((await ApproveAsync(second.StocktakeId)).Lines).PostedDelta);
        Assert.Equal(11, await OnHandAsync(app, milk));
        Assert.Equal([(now.AddDays(5), 2), (now.AddDays(10), 7), (now.AddDays(20), 2)], await LotsAsync());

        // 3. Đếm A 0 (thực tế 2 hộp A đã hỏng/bỏ), B 7, C 2 → 9; sau lúc đếm bán 2 (sổ FEFO lấy lô A) → duyệt: tồn 7 = thực tế, B chịu phần bán
        var third = await CreateAsync(app, "kk-lot-3", milk);
        await CountLotsAsync(third.StocktakeId, (lotA, null, 0), (lotB, null, 7), (lotC, null, 2));
        await app.RunAsync(async sp =>
        {
            var uow = sp.GetRequiredService<IUnitOfWork>();
            var inventory = sp.GetRequiredService<IInventoryService>();
            await uow.BeginTransactionAsync();
            await inventory.ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = milk, WarehouseID = Warehouse, ReservedProductQuantity = 2 });
            await inventory.SaleStockAsync(new SaleInventoryDto { ProductVariantID = milk, WarehouseID = Warehouse, SaleProductQuantity = 2 });
            await uow.SaveChangesAsync();
            await uow.CommitTransactionAsync();
            return 0;
        });
        await ApproveAsync(third.StocktakeId);
        Assert.Equal(7, await OnHandAsync(app, milk));
        Assert.Equal([(now.AddDays(10), 5), (now.AddDays(20), 2)], await LotsAsync());

        // 4. Đầu vào sai: lô của hàng khác / hàng không theo lô / lô mới thiếu hạn → 400
        var bad = await CreateAsync(app, "kk-lot-bad", milk, plain);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Service(sp).RecordCountsAsync(bad.StocktakeId, new RecordStocktakeCountsDto
        {
            Lines = [new StocktakeCountDto { ProductVariantId = plain, Lots = [new StocktakeLotCountInputDto { StockLotId = lotB, CountedQuantity = 1 }] }]
        })));
        await Assert.ThrowsAsync<BadRequestException>(() => CountLotsAsync(bad.StocktakeId, (999_999, null, 1)));
        await Assert.ThrowsAsync<BadRequestException>(() => CountLotsAsync(bad.StocktakeId, (null, null, 1)));
        await app.RunAsync(sp => Service(sp).CancelAsync(bad.StocktakeId));
    }
}
