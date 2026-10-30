using System.Net;
using System.Net.Http.Json;
using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// F&B 1e-2 (FB19-3, FB20, FB21): phiếu mua nhanh — nhập kho + giá vốn ngay, nguồn tiền két / chuyển khoản / tiền ứng,
// vượt hạn mức vẫn ghi nhưng chờ Admin duyệt (quy trách nhiệm, không đảo).
public class QuickPurchaseWorkflowTests
{
    private const int AdminId = 1;
    private const int StaffId = 20;

    private static IQuickPurchaseService Service(IServiceProvider sp) => sp.GetRequiredService<IQuickPurchaseService>();

    private static async Task<int> OnHandAsync(AppHarness app, int variantId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<Stock>().Where(x => x.ProductVariantID == variantId && x.WarehouseID == 1).Select(x => x.OnHand).SingleOrDefaultAsync();
    }

    // Nhân viên kho được gán kho 1 (vai trò nội bộ → được ghi là người ứng)
    private static async Task AddWarehouseStaffAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        db.Users.Add(new User { Id = StaffId, UserName = "qp-staff", Email = "qp@shop.invalid", RoleID = 4, HashedPassword = PasswordHashing.DisabledPasswordMarker });
        db.Set<UserWarehouse>().Add(new UserWarehouse { UserId = StaffId, WarehouseId = 1, CreatedAt = DateTime.UtcNow, CreatedByUserId = AdminId });
        await db.SaveChangesAsync();
    }

    private static CreateQuickPurchaseDto Market(string key, params QuickPurchasePaymentInputDto[] payments) => new()
    {
        IdempotencyKey = key, Place = "Chợ Bến Thành",
        Lines = [new() { ProductVariantId = 1, Quantity = 4, Amount = 100_000 }, new() { ProductVariantId = 3, Quantity = 3, Amount = 50_000 }],
        Payments = payments.ToList()
    };

    private static QuickPurchasePaymentInputDto Transfer(decimal amount) => new() { Source = QuickPurchasePaymentSource.Transfer, Amount = amount, Reference = "FT123" };

    [Fact]
    public void Payment_rules_require_matching_total_and_complete_source_details()
    {
        QuickPurchaseRules.ValidatePayments(150, [Transfer(100), new() { Source = QuickPurchasePaymentSource.Advance, Amount = 50, AdvancerName = "Chủ" }], "VND");
        foreach (var bad in new List<QuickPurchasePaymentInputDto>[]
        {
            [Transfer(100)],                                                                        // thiếu 50
            [new() { Source = QuickPurchasePaymentSource.Transfer, Amount = 150 }],                // thiếu mã giao dịch
            [new() { Source = QuickPurchasePaymentSource.Drawer, Amount = 150 }],                  // thiếu ca
            [new() { Source = QuickPurchasePaymentSource.Advance, Amount = 150 }],                 // thiếu người ứng
            [new() { Source = QuickPurchasePaymentSource.Advance, Amount = 150, AdvancerUserId = 2, AdvancerName = "x" }],
            [Transfer(150.5m)],                                                                     // VND không số lẻ
            []
        })
            Assert.Throws<BadRequestException>(() => QuickPurchaseRules.ValidatePayments(150, bad, "VND"));
        Assert.Throws<BadRequestException>(() => QuickPurchaseRules.ValidatePayments(0, [Transfer(1)], "VND"));
        Assert.Equal(QuickPurchaseStatus.Recorded, QuickPurchaseRules.StatusOnCreate(2_000_000, 2_000_000));
        Assert.Equal(QuickPurchaseStatus.PendingReview, QuickPurchaseRules.StatusOnCreate(2_000_001, 2_000_000));
        Assert.Equal(QuickPurchaseStatus.Recorded, QuickPurchaseRules.StatusOnCreate(9_000_000, 0));
        Assert.Equal(33_333.3333m, QuickPurchaseRules.UnitCost(100_000, 3));
    }

    [Fact]
    public async Task Slip_posts_stock_and_cost_once_creates_advance_and_replays_by_key()
    {
        await using var app = new AppHarness();
        await AddWarehouseStaffAsync(app);
        var before = (await OnHandAsync(app, 1), await OnHandAsync(app, 3));
        app.ActAs(StaffId, "Warehouse");
        var request = Market("market-1", Transfer(120_000), new() { Source = QuickPurchasePaymentSource.Advance, Amount = 30_000, AdvancerUserId = StaffId });
        var slip = await app.RunAsync(sp => Service(sp).CreateAsync(1, request));

        Assert.Equal((QuickPurchaseStatus.Recorded, 150_000m, 2_000_000m), (slip.Status, slip.TotalAmount, slip.ReviewThreshold));
        Assert.Equal([25_000m, 16_666.6667m], slip.Lines.OrderBy(x => x.ProductVariantId).Select(x => x.UnitCost));
        var advanceId = Assert.Single(slip.Payments, x => x.Source == QuickPurchasePaymentSource.Advance).ExpenseAdvanceId;
        Assert.NotNull(advanceId);

        var replay = await app.RunAsync(sp => Service(sp).CreateAsync(1, request));
        Assert.Equal(slip.QuickPurchaseId, replay.QuickPurchaseId);
        Assert.Equal((before.Item1 + 4, before.Item2 + 3), (await OnHandAsync(app, 1), await OnHandAsync(app, 3)));
        request.Lines[0].Amount = 90_000;
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Service(sp).CreateAsync(1, request)));

        await using var db = app.CreateDbContext();
        var ledger = await db.Set<InventoryTransaction>().Where(x => x.SourceType == InventorySourceType.QuickPurchase).ToListAsync();
        Assert.Equal(2, ledger.Count);
        Assert.All(ledger, x => Assert.NotNull(x.QuickPurchaseLineId));
        var advance = await db.Set<ExpenseAdvance>().SingleAsync(x => x.Id == advanceId);
        Assert.Equal((ExpenseAdvanceStatus.Open, 30_000m, StaffId), (advance.Status, advance.Amount, advance.AdvancerUserId!.Value));
    }

    [Fact]
    public async Task Over_limit_slip_is_recorded_at_once_then_reviewed_once_with_notifications()
    {
        await using var app = new AppHarness();
        await AddWarehouseStaffAsync(app);
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.PurchasingQuickPurchaseReviewAmount, 100_000, "test"));
        var before = await OnHandAsync(app, 1);
        app.ActAs(StaffId, "Warehouse");
        var slip = await app.RunAsync(sp => Service(sp).CreateAsync(1, Market("big", Transfer(150_000))));
        Assert.Equal((QuickPurchaseStatus.PendingReview, 100_000m), (slip.Status, slip.ReviewThreshold));
        Assert.Equal(before + 4, await OnHandAsync(app, 1));   // đã nhập kho, không chờ duyệt

        // Không phải Admin thì không duyệt được (controller Admin); Admin không duyệt cần lý do, quyết định một lần
        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Service(sp).ReviewAsync(slip.QuickPurchaseId, new ReviewQuickPurchaseDto { Approve = false })));
        var reviewed = await app.RunAsync(sp => Service(sp).ReviewAsync(slip.QuickPurchaseId, new ReviewQuickPurchaseDto { Approve = false, Note = "Giá cao bất thường" }));
        Assert.Equal((QuickPurchaseStatus.NotApproved, AdminId), (reviewed.Status, reviewed.ReviewedByUserId!.Value));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Service(sp).ReviewAsync(slip.QuickPurchaseId, new ReviewQuickPurchaseDto { Approve = true })));
        Assert.Equal(before + 4, await OnHandAsync(app, 1));   // không đảo tồn

        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using var db = app.CreateDbContext();
        var sent = await db.Set<UserNotification>().AsNoTracking().Include(x => x.Notification)
            .Where(x => x.Notification.NotificationType == NotificationTypes.QuickPurchaseReviewPending || x.Notification.NotificationType == NotificationTypes.QuickPurchaseReviewed)
            .Select(x => new { x.UserId, x.Notification.NotificationType, x.Notification.Message }).ToListAsync();
        Assert.Contains(sent, x => x.UserId == AdminId && x.NotificationType == NotificationTypes.QuickPurchaseReviewPending);
        Assert.Contains(sent, x => x.UserId == StaffId && x.NotificationType == NotificationTypes.QuickPurchaseReviewed && x.Message.Contains("Giá cao bất thường"));
    }

    [Fact]
    public async Task Drawer_payment_needs_store_manager_and_cash_and_rolls_back_everything_on_failure()
    {
        await using var app = new AppHarness();
        var (shiftId, cashier, manager) = await backend.Tests.Stores.PosPromotionTests.CounterAsync(app);   // cửa hàng trên kho 1
        app.ActAs(cashier, "Customer", "Cashier");
        await app.RunAsync(sp => sp.GetRequiredService<IPosShiftService>().AddCashMovementAsync(shiftId,
            new CashMovementRequestDto { Type = CashMovementType.PayIn, Amount = 100_000, Reason = "Tiền lẻ" }));
        var before = await OnHandAsync(app, 1);
        CreateQuickPurchaseDto Drawer(string key, decimal cash) => Market(key,
            new() { Source = QuickPurchasePaymentSource.Drawer, Amount = cash, ShiftId = shiftId }, Transfer(150_000 - cash));

        // Thu ngân không thao tác kho; quản lý chi quá tiền trong két → 409 và không có gì được ghi
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Service(sp).CreateAsync(1, Drawer("cashier", 50_000))));
        app.ActAs(manager, "Customer", "StoreManager");
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Service(sp).CreateAsync(1, Drawer("too-much", 120_000))));
        Assert.Equal(before, await OnHandAsync(app, 1));
        // Tên người ứng tự do chỉ Admin
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Service(sp).CreateAsync(1,
            Market("free-name", new QuickPurchasePaymentInputDto { Source = QuickPurchasePaymentSource.Advance, Amount = 150_000, AdvancerName = "Chủ" }))));

        var slip = await app.RunAsync(sp => Service(sp).CreateAsync(1, Drawer("ok", 80_000)));
        var cash = Assert.Single(slip.Payments, x => x.Source == QuickPurchasePaymentSource.Drawer);
        Assert.NotNull(cash.CashMovementId);
        Assert.Equal(before + 4, await OnHandAsync(app, 1));
        var shift = await app.RunAsync(sp => sp.GetRequiredService<IPosShiftService>().GetAsync(shiftId));
        Assert.Equal(20_000m, shift.ExpectedCash);
        Assert.Contains(shift.CashMovements, x => x.Type == CashMovementType.PayOut && x.Amount == 80_000 && x.Reason!.Contains(slip.Code));
        Assert.Single((await app.RunAsync(sp => Service(sp).QueryAsync(new QuickPurchaseQueryDto { WarehouseId = 1 }))).Items);
    }

    [Fact]
    public async Task Purchase_unit_lines_convert_to_base_quantity_and_bad_input_saves_nothing()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        var unit = Assert.Single(await app.RunAsync(sp => sp.GetRequiredService<IPurchaseUnitService>().SetAsync(1, [new() { Name = "Thùng", Factor = 3 }])));
        var before = await OnHandAsync(app, 1);
        var request = new CreateQuickPurchaseDto
        {
            IdempotencyKey = "boxes", Lines = [new() { ProductVariantId = 1, PurchaseUnitId = unit.PurchaseUnitId, PurchaseQty = 2, Amount = 60_000 }],
            Payments = [new() { Source = QuickPurchasePaymentSource.Advance, Amount = 60_000, AdvancerName = "Chủ shop" }]
        };
        var slip = await app.RunAsync(sp => Service(sp).CreateAsync(1, request));
        Assert.Equal((6, 2, "Thùng", 10_000m), (slip.Lines[0].Quantity, slip.Lines[0].PurchaseQty!.Value, slip.Lines[0].PurchaseUnitName, slip.Lines[0].UnitCost));
        Assert.Equal(before + 6, await OnHandAsync(app, 1));

        foreach (var change in new Action<CreateQuickPurchaseDto>[]
        {
            x => x.Lines[0].Quantity = 5,                    // số gốc không khớp 2 × 3
            x => x.Lines[0].PurchaseUnitId = null,           // thiếu đơn vị đi kèm số mua
            x => x.Payments[0].Amount = 50_000,              // tổng trả lệch
            x => x.Lines.Add(new() { ProductVariantId = 1, Quantity = 1, Amount = 0 })   // trùng hàng
        })
        {
            var bad = new CreateQuickPurchaseDto
            {
                IdempotencyKey = Guid.NewGuid().ToString("N"),
                Lines = [new() { ProductVariantId = 1, PurchaseUnitId = unit.PurchaseUnitId, PurchaseQty = 2, Amount = 60_000 }],
                Payments = [new() { Source = QuickPurchasePaymentSource.Transfer, Amount = 60_000, Reference = "FT" }]
            };
            change(bad);
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Service(sp).CreateAsync(1, bad)));
        }
        await using var db = app.CreateDbContext();
        Assert.Equal(1, await db.Set<QuickPurchase>().CountAsync());
    }

    [Fact]
    public async Task Http_roles_and_manual_receipt_cannot_fake_quick_purchase_source()
    {
        await using var app = await AppHarness.StartHttpAsync();
        await AddWarehouseStaffAsync(app);
        app.ActAs(3, "Customer");
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.PostAsJsonAsync("/api/warehouses/1/quick-purchases", Market("c", Transfer(150_000)))).StatusCode);
        app.ActAs(StaffId, "Warehouse");
        var created = await app.Http.PostAsJsonAsync("/api/warehouses/1/quick-purchases", Market("http", Transfer(150_000)));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var slip = (await created.Content.ReadFromJsonAsync<QuickPurchaseDto>())!;
        Assert.Equal(HttpStatusCode.OK, (await app.Http.GetAsync($"/api/quick-purchases/{slip.QuickPurchaseId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.PostAsJsonAsync("/api/warehouses/2/quick-purchases", Market("other", Transfer(150_000)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.PostAsJsonAsync($"/api/admin/quick-purchases/{slip.QuickPurchaseId}/review", new { approve = true })).StatusCode);

        app.ActAs(AdminId, "Admin");
        var fake = await app.Http.PostAsJsonAsync("/api/Inventory/receive",
            new { productVariantID = 1, warehouseID = 1, receivedProductQuantity = 1, sourceType = (int)InventorySourceType.QuickPurchase, quickPurchaseLineId = slip.Lines[0].LineId });
        Assert.Equal(HttpStatusCode.BadRequest, fake.StatusCode);
    }
}
