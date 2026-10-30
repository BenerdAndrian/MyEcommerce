using System.Net;
using System.Net.Http.Json;
using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

public class PurchaseUnitWorkflowTests
{
    private static IPurchaseUnitService Units(IServiceProvider sp) => sp.GetRequiredService<IPurchaseUnitService>();
    private static IPurchaseOrderService Orders(IServiceProvider sp) => sp.GetRequiredService<IPurchaseOrderService>();

    private static async Task<(int Partner, int Unit)> SetupAsync(AppHarness app)
    {
        app.ActAs(1, "Admin");
        var partner = await app.RunAsync(sp => sp.GetRequiredService<IPartnerService>().CreateAsync(
            new PartnerUpsertDto { Code = "UNITS", Name = "Nhà cung cấp đơn vị mua", PartnerType = PartnerType.Supplier }));
        var units = await app.RunAsync(sp => Units(sp).SetAsync(1, [new() { Name = "Thùng", Factor = 3 }]));
        return (partner.PartnerId, Assert.Single(units).PurchaseUnitId);
    }

    private static PurchaseOrderUpsertDto Request(int partner, int unit, int quantity = 100) => new()
    {
        PartnerId = partner, WarehouseId = 1, OtherCosts = 300,
        Lines = [new() { ProductVariantId = 1, PurchaseUnitId = unit, PurchaseQty = quantity, UnitPrice = 10_001, DiscountAmount = 100, TaxRate = 10 }]
    };

    [Fact]
    public void Unit_rules_reject_ambiguous_names_bad_factors_and_quantity_overflow()
    {
        Assert.Null(PurchaseUnitRules.Validate([new() { Name = "Thùng", Factor = 30 }]));
        Assert.NotNull(PurchaseUnitRules.Validate([new() { Name = "Box", Factor = 2 }, new() { Name = " box ", Factor = 3 }]));
        Assert.NotNull(PurchaseUnitRules.Validate([new() { Name = "", Factor = 2 }]));
        Assert.NotNull(PurchaseUnitRules.Validate([new() { Name = "Box", Factor = 1 }]));
        Assert.NotNull(PurchaseUnitRules.Validate([new() { Name = "Box", Factor = PurchaseUnitRules.MaxFactor + 1 }]));
        Assert.Throws<BadRequestException>(() => PurchaseUnitRules.BaseQuantity(int.MaxValue, 3));
        Assert.Throws<BadRequestException>(() => PurchaseUnitRules.BaseQuantity(0, 3));
        Assert.Throws<BadRequestException>(() => PurchaseUnitRules.PurchaseQuantity(10, 3));
        Assert.Equal(90, PurchaseUnitRules.BaseQuantity(3, 30));
    }

    [Fact]
    public async Task Unit_replacement_preserves_identity_deactivates_missing_and_rejects_wrong_variant()
    {
        await using var app = new AppHarness();
        var (_, unitId) = await SetupAsync(app);
        var edited = await app.RunAsync(sp => Units(sp).SetAsync(1, [new() { Name = " thùng ", Factor = 30 }, new() { Name = "Lốc", Factor = 6 }]));
        Assert.Equal(30, edited.Single(x => x.PurchaseUnitId == unitId).Factor);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Units(sp).ResolveAsync(3, unitId)));
        await app.RunAsync(sp => Units(sp).SetAsync(1, [new() { Name = "Lốc", Factor = 6 }]));
        Assert.Single(await app.RunAsync(sp => Units(sp).GetAsync(1, true)));
        Assert.False((await app.RunAsync(sp => Units(sp).GetAsync(1, false))).Single(x => x.PurchaseUnitId == unitId).IsActive);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Units(sp).ResolveAsync(1, unitId)));
        var enabled = await app.RunAsync(sp => Units(sp).SetAsync(1, [new() { Name = "Thùng", Factor = 3 }]));
        Assert.Equal(unitId, enabled.Single(x => x.IsActive).PurchaseUnitId);
        await using (var db = app.CreateDbContext())
        {
            var product = await db.Set<ProductVariants>().Where(x => x.Id == 3).Select(x => x.Product).SingleAsync();
            product.StockTracking = ProductStockTracking.Recipe;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Units(sp).SetAsync(3, [new() { Name = "Box", Factor = 2 }])));
    }

    [Fact]
    public async Task Purchase_totals_receipts_and_landed_cost_use_exact_snapshot_not_rounded_base_price()
    {
        await using var app = new AppHarness();
        var (partner, unitId) = await SetupAsync(app);
        var po = await app.RunAsync(sp => Orders(sp).CreateAsync(Request(partner, unitId)));
        var line = Assert.Single(po.Lines);
        Assert.Equal((300, 100, 3, 10_001m, 3_333.67m), (line.OrderedQty, line.PurchaseQty, line.PurchaseUnitFactor, line.PurchaseUnitPrice, line.UnitPrice));
        Assert.Equal(unitId, line.PurchaseUnitId);
        Assert.Equal((1_000_100m, 1_000_000m, 100_000m, 1_100_300m), (po.SubTotal, line.LineTotal, po.TaxTotal, po.GrandTotal));
        await app.RunAsync(sp => Units(sp).SetAsync(1, [new() { Name = "Thùng", Factor = 30 }]));
        await app.RunAsync(sp => Orders(sp).IssueAsync(po.PurchaseOrderId));
        var receipt = new CreateGoodsReceiptDto { IdempotencyKey = "units-first", Lines = [new() { PurchaseOrderLineId = line.LineId, DeliveredQty = 150 }] };
        var first = await app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId, receipt));
        var replay = await app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId, receipt));
        Assert.Equal(first.ReceiptId, replay.ReceiptId);
        var partial = await app.RunAsync(sp => Orders(sp).GetAsync(po.PurchaseOrderId));
        Assert.Equal(550_300m, partial.ReceivedValue);
        Assert.Equal(3, partial.Lines[0].PurchaseUnitFactor);
        await app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId,
            new CreateGoodsReceiptDto { IdempotencyKey = "units-second", Lines = [new() { PurchaseOrderLineId = line.LineId, DeliveredQty = 150 }] }));
        var done = await app.RunAsync(sp => Orders(sp).GetAsync(po.PurchaseOrderId));
        Assert.Equal(PurchaseOrderStatus.Received, done.Status);
        Assert.Equal(1_100_300m, done.AmountDue);
        await using var db = app.CreateDbContext();
        var receiptLineIds = await db.Set<GoodsReceiptLine>().Where(x => x.PurchaseOrderLineId == line.LineId).Select(x => x.Id).ToListAsync();
        var entries = await db.Set<InventoryTransaction>().Where(x => x.GoodsReceiptLineId != null && receiptLineIds.Contains(x.GoodsReceiptLineId.Value)).ToListAsync();
        Assert.Equal(300, entries.Sum(x => x.Quantity));
        Assert.All(entries, x => Assert.Equal(3_334.3333m, x.UnitCost));
        var html = await app.RunAsync(sp => Orders(sp).RenderDocumentAsync(po.PurchaseOrderId));
        Assert.Contains("100 Thùng (300)", WebUtility.HtmlDecode(html));
    }

    [Fact]
    public async Task Changing_issued_quantity_reprices_using_the_original_purchase_factor()
    {
        await using var app = new AppHarness();
        var (partner, unit) = await SetupAsync(app);
        var request = Request(partner, unit, 2);
        request.OtherCosts = 0;
        request.Lines[0].DiscountAmount = 0;
        request.Lines[0].TaxRate = 0;
        var po = await app.RunAsync(sp => Orders(sp).CreateAsync(request));
        var lineId = po.Lines[0].LineId;
        await app.RunAsync(sp => Orders(sp).IssueAsync(po.PurchaseOrderId));
        await app.RunAsync(sp => Units(sp).SetAsync(1, []));
        var changed = await app.RunAsync(sp => Orders(sp).ChangeOrderedQtyAsync(po.PurchaseOrderId, lineId, 9));
        Assert.Equal((9, 3, 30_003m), (changed.Lines[0].OrderedQty, changed.Lines[0].PurchaseQty, changed.GrandTotal));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).ChangeOrderedQtyAsync(po.PurchaseOrderId, lineId, 10)));
        Assert.Equal(30_003m, (await app.RunAsync(sp => Orders(sp).GetAsync(po.PurchaseOrderId))).GrandTotal);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CreateAsync(request)));
    }

    [Fact]
    public async Task Contradictory_purchase_inputs_are_rejected_without_saving_a_po()
    {
        await using var app = new AppHarness();
        var (partner, unit) = await SetupAsync(app);
        foreach (var change in new Action<PurchaseOrderLineInputDto>[]
        {
            x => x.OrderedQty = 1,
            x => x.PurchaseQty = int.MaxValue,
            x => x.PurchaseQty = null,
            x => x.PurchaseUnitId = null,
            x => x.UnitPrice = 1.234m
        })
        {
            var request = Request(partner, unit);
            change(request.Lines[0]);
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CreateAsync(request)));
        }
        await using var db = app.CreateDbContext();
        Assert.Empty(await db.Set<PurchaseOrder>().ToListAsync());
    }

    [Fact]
    public async Task Http_limits_unit_configuration_to_admin_and_hides_purchase_prices_from_receivers()
    {
        await using var app = await AppHarness.StartHttpAsync();
        var (partner, unit) = await SetupAsync(app);
        await using (var db = app.CreateDbContext())
        {
            db.Users.Add(new User { Id = 20, UserName = "unit-receiver", Email = "units@shop.invalid", RoleID = 4, HashedPassword = PasswordHashing.DisabledPasswordMarker });
            db.Set<UserWarehouse>().Add(new UserWarehouse { UserId = 20, WarehouseId = 1, CreatedAt = DateTime.UtcNow, CreatedByUserId = 1 });
            await db.SaveChangesAsync();
        }
        var created = await app.Http.PostAsJsonAsync("/api/admin/purchase-orders", Request(partner, unit));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var po = (await created.Content.ReadFromJsonAsync<PurchaseOrderDto>())!;
        Assert.Equal(HttpStatusCode.OK, (await app.Http.PostAsJsonAsync($"/api/admin/purchase-orders/{po.PurchaseOrderId}/issue", new { })).StatusCode);
        app.ActAs(20, "Warehouse");
        Assert.Equal(HttpStatusCode.OK, (await app.Http.GetAsync("/api/variants/1/purchase-units")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.PutAsJsonAsync("/api/admin/variants/1/purchase-units", Array.Empty<PurchaseUnitUpsertDto>())).StatusCode);
        var view = await app.Http.GetFromJsonAsync<PurchaseOrderDto>($"/api/warehouse/purchase-orders/{po.PurchaseOrderId}");
        Assert.Equal(100, view!.Lines[0].PurchaseQty);
        Assert.Null(view.Lines[0].PurchaseUnitPrice);
        Assert.Null(view.Lines[0].UnitPrice);
        Assert.Null(view.GrandTotal);
        app.ActAs(3, "Customer");
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.GetAsync("/api/variants/1/purchase-units")).StatusCode);
    }
}
