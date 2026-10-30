using System.Net;
using System.Net.Http.Json;
using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// F&B 1e-3 (FB20b–d): sổ hoàn ứng append-only — hoàn từ két (quản lý) / chuyển khoản (Admin), đảo dòng có lý do,
// chuyển phần còn lại thành vốn góp, báo cáo vốn nhập hàng theo nguồn tiền, nhắc khoản quá hạn.
public class ExpenseAdvanceWorkflowTests
{
    private const int AdminId = 1;
    private const int StaffId = 20;

    private static IExpenseAdvanceService Advances(IServiceProvider sp) => sp.GetRequiredService<IExpenseAdvanceService>();

    private static async Task AddWarehouseStaffAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        db.Users.Add(new User { Id = StaffId, UserName = "ea-staff", Email = "ea@shop.invalid", RoleID = 4, HashedPassword = PasswordHashing.DisabledPasswordMarker });
        db.Set<UserWarehouse>().Add(new UserWarehouse { UserId = StaffId, WarehouseId = 1, CreatedAt = DateTime.UtcNow, CreatedByUserId = AdminId });
        await db.SaveChangesAsync();
    }

    // Phiếu mua nhanh 150 000 trả toàn bộ bằng tiền ứng của `advancer` → id khoản ứng
    private static async Task<int> AdvanceAsync(AppHarness app, int advancer, string key)
    {
        app.ActAs(AdminId, "Admin");
        var slip = await app.RunAsync(sp => sp.GetRequiredService<IQuickPurchaseService>().CreateAsync(1, new CreateQuickPurchaseDto
        {
            IdempotencyKey = key, Lines = [new() { ProductVariantId = 1, Quantity = 3, Amount = 150_000 }],
            Payments = [new() { Source = QuickPurchasePaymentSource.Advance, Amount = 150_000, AdvancerUserId = advancer }]
        }));
        return slip.Payments[0].ExpenseAdvanceId!.Value;
    }

    private static ReimburseExpenseAdvanceDto Drawer(string key, decimal amount, int shiftId) =>
        new() { IdempotencyKey = key, Amount = amount, Method = ExpenseAdvanceReimbursementMethod.Drawer, ShiftId = shiftId };

    private static ReimburseExpenseAdvanceDto Transfer(string key, decimal amount) =>
        new() { IdempotencyKey = key, Amount = amount, Method = ExpenseAdvanceReimbursementMethod.Transfer, Reference = "FT-" + key };

    [Fact]
    public void Balance_comes_from_the_ledger_with_reversals_and_capital()
    {
        ExpenseAdvanceEntry E(int id, ExpenseAdvanceEntryKind kind, decimal amount, int? reverses = null) =>
            new() { Id = id, Kind = kind, Amount = amount, ReversesEntryId = reverses, IdempotencyKey = id.ToString() };
        Assert.Equal(ExpenseAdvanceStatus.Open, ExpenseAdvanceRules.Compute(100, []).Status);
        var partial = ExpenseAdvanceRules.Compute(100, [E(1, ExpenseAdvanceEntryKind.Reimbursement, 40)]);
        Assert.Equal((40m, 60m, ExpenseAdvanceStatus.PartiallyReimbursed), (partial.Reimbursed, partial.Outstanding, partial.Status));
        var reversed = ExpenseAdvanceRules.Compute(100, [E(1, ExpenseAdvanceEntryKind.Reimbursement, 40), E(2, ExpenseAdvanceEntryKind.Reversal, 40, 1)]);
        Assert.Equal((0m, 100m, ExpenseAdvanceStatus.Open), (reversed.Reimbursed, reversed.Outstanding, reversed.Status));
        var capital = ExpenseAdvanceRules.Compute(100, [E(1, ExpenseAdvanceEntryKind.Reimbursement, 40), E(2, ExpenseAdvanceEntryKind.CapitalConversion, 60)]);
        Assert.Equal((60m, 0m, ExpenseAdvanceStatus.ConvertedToCapital), (capital.Capital, capital.Outstanding, capital.Status));
        Assert.Equal(ExpenseAdvanceStatus.Reimbursed, ExpenseAdvanceRules.Compute(100, [E(1, ExpenseAdvanceEntryKind.Reimbursement, 100)]).Status);

        Assert.Throws<BadRequestException>(() => ExpenseAdvanceRules.EnsureReimbursable(61, 60, "VND"));
        Assert.Throws<BadRequestException>(() => ExpenseAdvanceRules.EnsureReimbursable(10.5m, 60, "VND"));
        Assert.Throws<ConflictException>(() => ExpenseAdvanceRules.EnsureReimbursable(1, 0, "VND"));
        var now = new DateTime(2026, 10, 30, 0, 0, 0, DateTimeKind.Utc);
        Assert.True(ExpenseAdvanceRules.DueForReminder(now.AddDays(-7), null, 1, 7, now));
        Assert.False(ExpenseAdvanceRules.DueForReminder(now.AddDays(-6), null, 1, 7, now));
        Assert.False(ExpenseAdvanceRules.DueForReminder(now.AddDays(-20), now.AddDays(-3), 1, 7, now));
        Assert.False(ExpenseAdvanceRules.DueForReminder(now.AddDays(-20), null, 1, 0, now));
        Assert.False(ExpenseAdvanceRules.DueForReminder(now.AddDays(-20), null, 0, 7, now));
    }

    [Fact]
    public async Task Drawer_and_transfer_reimbursements_reversal_capital_and_funding_report()
    {
        await using var app = new AppHarness();
        await AddWarehouseStaffAsync(app);
        var (shiftId, cashier, manager) = await backend.Tests.Stores.PosPromotionTests.CounterAsync(app);   // cửa hàng trên kho 1
        app.ActAs(cashier, "Customer", "Cashier");
        await app.RunAsync(sp => sp.GetRequiredService<IPosShiftService>().AddCashMovementAsync(shiftId,
            new CashMovementRequestDto { Type = CashMovementType.PayIn, Amount = 200_000, Reason = "Tiền lẻ" }));
        var id = await AdvanceAsync(app, StaffId, "market");

        // Quản lý hoàn 50 000 từ két; gửi lại cùng khóa không chi lần hai; không vượt số nợ; chuyển khoản chỉ Admin
        app.ActAs(manager, "Customer", "StoreManager");
        var partial = await app.RunAsync(sp => Advances(sp).ReimburseAsync(id, Drawer("d1", 50_000, shiftId)));
        Assert.Equal((ExpenseAdvanceStatus.PartiallyReimbursed, 100_000m), (partial.Status, partial.OutstandingAmount));
        await app.RunAsync(sp => Advances(sp).ReimburseAsync(id, Drawer("d1", 50_000, shiftId)));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Advances(sp).ReimburseAsync(id, Drawer("d1", 40_000, shiftId))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Advances(sp).ReimburseAsync(id, Drawer("d2", 100_001, shiftId))));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Advances(sp).ReimburseAsync(id, Transfer("t0", 10_000))));
        var shift = await app.RunAsync(sp => sp.GetRequiredService<IPosShiftService>().GetAsync(shiftId));
        Assert.Equal(150_000m, shift.ExpectedCash);
        Assert.Single(shift.CashMovements, x => x.Type == CashMovementType.PayOut);

        app.ActAs(AdminId, "Admin");
        var paid = await app.RunAsync(sp => Advances(sp).ReimburseAsync(id, Transfer("t1", 100_000)));
        Assert.Equal((ExpenseAdvanceStatus.Reimbursed, 0m), (paid.Status, paid.OutstandingAmount));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Advances(sp).ReimburseAsync(id, Transfer("t2", 1))));

        // Đảo dòng chuyển khoản ghi nhầm → còn nợ lại; không đảo hai lần; phần còn lại chuyển thành vốn góp
        var transferEntry = paid.Entries.Single(x => x.Method == ExpenseAdvanceReimbursementMethod.Transfer).EntryId;
        var undone = await app.RunAsync(sp => Advances(sp).ReverseAsync(id, transferEntry, new ExpenseAdvanceDecisionDto { IdempotencyKey = "r1", Reason = "Ghi nhầm mã giao dịch" }));
        Assert.Equal((ExpenseAdvanceStatus.PartiallyReimbursed, 100_000m), (undone.Status, undone.OutstandingAmount));
        Assert.True(undone.Entries.Single(x => x.EntryId == transferEntry).Reversed);
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Advances(sp).ReverseAsync(id, transferEntry, new ExpenseAdvanceDecisionDto { IdempotencyKey = "r2", Reason = "x x x" })));
        var capital = await app.RunAsync(sp => Advances(sp).ConvertToCapitalAsync(id, new ExpenseAdvanceDecisionDto { IdempotencyKey = "c1", Reason = "Chủ không lấy lại" }));
        Assert.Equal((ExpenseAdvanceStatus.ConvertedToCapital, 100_000m, 0m), (capital.Status, capital.CapitalAmount, capital.OutstandingAmount));
        Assert.Equal(4, capital.Entries.Count);   // sổ chỉ thêm dòng

        var report = await app.RunAsync(sp => Advances(sp).FundingReportAsync(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1), 1));
        Assert.Equal((1, 150_000m, 150_000m, 50_000m, 0m, 100_000m, 0m),
            (report.SlipCount, report.TotalSpent, report.Advanced, report.AdvanceReimbursedFromDrawer, report.AdvanceReimbursedByTransfer, report.AdvanceConvertedToCapital, report.AdvanceOutstanding));

        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using var db = app.CreateDbContext();
        var told = await db.Set<UserNotification>().AsNoTracking().Include(x => x.Notification)
            .CountAsync(x => x.UserId == StaffId && x.Notification.NotificationType == NotificationTypes.ExpenseAdvanceUpdated);
        Assert.Equal(4, told);
    }

    [Fact]
    public async Task Advancer_cannot_reimburse_self_and_others_cannot_see_it()
    {
        await using var app = new AppHarness();
        var (shiftId, cashier, manager) = await backend.Tests.Stores.PosPromotionTests.CounterAsync(app);
        var id = await AdvanceAsync(app, manager, "own");
        app.ActAs(manager, "Customer", "StoreManager");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Advances(sp).ReimburseAsync(id, Drawer("self", 10_000, shiftId))));
        Assert.Single(await app.RunAsync(sp => Advances(sp).MineAsync()));
        Assert.Equal(id, (await app.RunAsync(sp => Advances(sp).GetAsync(id))).ExpenseAdvanceId);
        app.ActAs(cashier, "Customer", "Cashier");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Advances(sp).GetAsync(id)));
    }

    [Fact]
    public async Task Overdue_advances_are_reminded_once_per_period()
    {
        await using var app = new AppHarness();
        await AddWarehouseStaffAsync(app);
        var id = await AdvanceAsync(app, StaffId, "old");
        await using (var db = app.CreateDbContext())
        {
            (await db.Set<ExpenseAdvance>().SingleAsync(x => x.Id == id)).CreatedAt = DateTime.UtcNow.AddDays(-8);
            await db.SaveChangesAsync();
        }
        Assert.Equal(1, await app.RunAsync(sp => Advances(sp).SendOverdueRemindersAsync()));
        Assert.Equal(0, await app.RunAsync(sp => Advances(sp).SendOverdueRemindersAsync()));
        var overdue = await app.RunAsync(sp => Advances(sp).QueryAsync(new ExpenseAdvanceQueryDto { OverdueOnly = true }));
        Assert.True(Assert.Single(overdue.Items).Overdue);

        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using var check = app.CreateDbContext();
        var users = await check.Set<UserNotification>().AsNoTracking().Include(x => x.Notification)
            .Where(x => x.Notification.NotificationType == NotificationTypes.ExpenseAdvanceOverdue).Select(x => x.UserId).ToListAsync();
        Assert.Contains(AdminId, users);
        Assert.Contains(StaffId, users);   // nhân viên kho phụ trách kho 1

        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.PurchasingAdvanceReminderDays, 0, "tắt nhắc"));
        Assert.Empty((await app.RunAsync(sp => Advances(sp).QueryAsync(new ExpenseAdvanceQueryDto { OverdueOnly = true }))).Items);
    }

    [Fact]
    public async Task Http_roles_for_ledger_actions()
    {
        await using var app = await AppHarness.StartHttpAsync();
        await AddWarehouseStaffAsync(app);
        // Chế độ HTTP: danh tính đi theo request → lập phiếu qua API
        app.ActAs(AdminId, "Admin");
        var created = await app.Http.PostAsJsonAsync("/api/warehouses/1/quick-purchases", new CreateQuickPurchaseDto
        {
            IdempotencyKey = "http", Lines = [new() { ProductVariantId = 1, Quantity = 3, Amount = 150_000 }],
            Payments = [new() { Source = QuickPurchasePaymentSource.Advance, Amount = 150_000, AdvancerUserId = StaffId }]
        });
        var id = (await created.Content.ReadFromJsonAsync<QuickPurchaseDto>())!.Payments[0].ExpenseAdvanceId!.Value;
        app.ActAs(StaffId, "Warehouse");
        Assert.Equal(HttpStatusCode.OK, (await app.Http.GetAsync("/api/expense-advances/mine")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.PostAsJsonAsync($"/api/expense-advances/{id}/reimbursements", Transfer("x", 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.PostAsJsonAsync($"/api/admin/expense-advances/{id}/convert-to-capital",
            new ExpenseAdvanceDecisionDto { IdempotencyKey = "c", Reason = "abc" })).StatusCode);
        app.ActAs(3, "Customer");
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.GetAsync($"/api/expense-advances/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.GetAsync("/api/expense-advances")).StatusCode);
        app.ActAs(AdminId, "Admin");
        Assert.Equal(HttpStatusCode.OK, (await app.Http.GetAsync($"/api/admin/reports/purchase-funding?from=2026-01-01T00:00:00Z&to=2030-01-01T00:00:00Z")).StatusCode);
    }
}
