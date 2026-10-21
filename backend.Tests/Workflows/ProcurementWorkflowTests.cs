using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Mua hàng / gia công P1 (user duyệt 2026-10-21, design/procurement.md §12): đối tác, PO Draft → Issued → nhận theo đợt,
// hàng đạt vào kho qua InventoryService (nguồn PurchaseOrder), hàng loại không vào kho, giao dư chờ Admin duyệt,
// kho nhận không thấy giá, gửi lại cùng khóa không nhập 2 lần, đóng thiếu cần lý do, "đang về".
public class ProcurementWorkflowTests
{
    private const int AdminId = 1;
    private const int StaffWh1 = 20;   // Warehouse, kho 1
    private const int StaffWh2 = 21;   // Warehouse, kho 2

    private static IPartnerService Partners(IServiceProvider sp) => sp.GetRequiredService<IPartnerService>();
    private static IPurchaseOrderService Orders(IServiceProvider sp) => sp.GetRequiredService<IPurchaseOrderService>();

    private static async Task<AppHarness> NewAppAsync()
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
        {
            foreach (var id in new[] { StaffWh1, StaffWh2 })
                db.Users.Add(new es.User
                {
                    Id = id, UserName = $"staff{id}", Email = $"staff{id}@shop.invalid",
                    HashedPassword = PasswordHashing.DisabledPasswordMarker, RoleID = 4, EmailConfirmedAt = DateTime.UtcNow
                });
            await db.SaveChangesAsync();
        }
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IWarehouseStaffService>().AssignAsync(StaffWh1, 1));
        await app.RunAsync(sp => sp.GetRequiredService<IWarehouseStaffService>().AssignAsync(StaffWh2, 2));
        return app;
    }

    private static Task<PartnerDto> PartnerAsync(AppHarness app, string code = "NCC01") =>
        app.RunAsync(sp => Partners(sp).CreateAsync(new PartnerUpsertDto { Code = code, Name = "Nhà cung cấp " + code, PartnerType = PartnerType.Supplier }));

    private static PurchaseOrderUpsertDto PoDto(int partnerId) => new()
    {
        PartnerId = partnerId,
        WarehouseId = 1,
        ExpectedAt = DateTime.UtcNow.AddDays(7),
        OtherCosts = 50_000,
        Lines =
        [
            new() { ProductVariantId = 1, OrderedQty = 10, UnitPrice = 100_000, DiscountAmount = 50_000, TaxRate = 10 },
            new() { ProductVariantId = 3, OrderedQty = 4, UnitPrice = 250_000, TaxRate = 8 }
        ]
    };

    private static async Task<int> OnHandAsync(AppHarness app, int variantId, int warehouseId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<es.Stock>().Where(x => x.ProductVariantID == variantId && x.WarehouseID == warehouseId).SumAsync(x => (int?)x.OnHand) ?? 0;
    }

    [Fact]
    public void Line_amounts_split_and_status_rules()
    {
        var money = PurchaseOrderRules.LineAmounts(3, 33_333.33m, 0, 10, "VND");
        Assert.Equal((100_000m, 10_000m), (money.LineTotal, money.Tax));   // VND làm tròn 0 chữ số
        Assert.Equal(0m, PurchaseOrderRules.LineAmounts(1, 100, 500, 10, "VND").LineTotal);   // chiết khấu không làm âm

        Assert.Equal(new PurchaseOrderRules.ReceiptSplit(5, 0), PurchaseOrderRules.SplitDelivery(10, 0, 6, 1));
        Assert.Equal(new PurchaseOrderRules.ReceiptSplit(2, 3), PurchaseOrderRules.SplitDelivery(10, 8, 5, 0));
        Assert.Equal(new PurchaseOrderRules.ReceiptSplit(0, 4), PurchaseOrderRules.SplitDelivery(10, 10, 4, 0));
        Assert.Throws<BadRequestException>(() => PurchaseOrderRules.SplitDelivery(10, 0, 2, 3));

        Assert.Equal(PurchaseOrderStatus.Received, PurchaseOrderRules.StatusAfterReceipt([new() { OrderedQty = 2, ReceivedQty = 3 }]));
        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, PurchaseOrderRules.StatusAfterReceipt([new() { OrderedQty = 2, ReceivedQty = 1 }, new() { OrderedQty = 1 }]));
        Assert.Equal(PurchaseOrderStatus.Issued, PurchaseOrderRules.StatusAfterReceipt([new() { OrderedQty = 2 }]));
    }

    [Fact]
    public async Task Partners_have_unique_codes_valid_types_and_inactive_ones_cannot_get_new_orders()
    {
        await using var app = await NewAppAsync();
        var partner = await app.RunAsync(sp => Partners(sp).CreateAsync(new PartnerUpsertDto
            { Code = " xuong-a ", Name = "Xưởng may A", PartnerType = PartnerType.Supplier | PartnerType.Manufacturer, TaxCode = "0312345678" }));
        Assert.Equal("XUONG-A", partner.Code);

        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Partners(sp).CreateAsync(new PartnerUpsertDto { Code = "XUONG-A", Name = "Trùng", PartnerType = PartnerType.Supplier })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Partners(sp).CreateAsync(new PartnerUpsertDto { Code = "X", Name = "Sai loại", PartnerType = 0 })));

        var manufacturers = await app.RunAsync(sp => Partners(sp).QueryAsync(new PartnerQueryDto { Type = PartnerType.Manufacturer }));
        Assert.Contains(manufacturers.Items, x => x.PartnerId == partner.PartnerId);
        var updated = await app.RunAsync(sp => Partners(sp).UpdateAsync(partner.PartnerId, new PartnerUpsertDto
            { Code = "XUONG-A", Name = "Xưởng may A2", PartnerType = PartnerType.Manufacturer, PaymentTermsDays = 30 }));
        Assert.Equal(("Xưởng may A2", (int?)30), (updated.Name, updated.PaymentTermsDays));

        await app.RunAsync(sp => Partners(sp).SetActiveAsync(partner.PartnerId, false));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CreateAsync(PoDto(partner.PartnerId))));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Partners(sp).GetAsync(999999)));
    }

    [Fact]
    public async Task Draft_po_computes_totals_is_editable_until_issued_and_validates_lines()
    {
        await using var app = await NewAppAsync();
        var partner = await PartnerAsync(app);

        var po = await app.RunAsync(sp => Orders(sp).CreateAsync(PoDto(partner.PartnerId)));
        Assert.Equal(PurchaseOrderStatus.Draft, po.Status);
        Assert.StartsWith($"PO-{DateTime.UtcNow.Year}-", po.Code);
        // Tạm tính 10×100k + 4×250k = 2.000.000; chiết khấu 50k; VAT (950k×10 % + 1.000k×8 %) = 175k; + chi phí 50k
        Assert.Equal((2_000_000m, 50_000m, 175_000m, 2_125_000m + 50_000m), (po.SubTotal!.Value, po.DiscountTotal!.Value, po.TaxTotal!.Value, po.GrandTotal!.Value));

        var edit = PoDto(partner.PartnerId);
        edit.Lines = [new() { ProductVariantId = 1, OrderedQty = 2, UnitPrice = 100_000 }];
        var edited = await app.RunAsync(sp => Orders(sp).UpdateDraftAsync(po.PurchaseOrderId, edit));
        Assert.Single(edited.Lines);
        await using (var db = app.CreateDbContext())
            Assert.Equal(1, await db.Set<PurchaseOrderLine>().CountAsync(x => x.PurchaseOrderId == po.PurchaseOrderId));

        var bad = PoDto(partner.PartnerId);
        bad.Lines = [new() { ProductVariantId = 1, OrderedQty = 1, UnitPrice = 1 }, new() { ProductVariantId = 1, OrderedQty = 2, UnitPrice = 1 }];
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CreateAsync(bad)));   // trùng variant
        bad.Lines = [new() { ProductVariantId = 999999, OrderedQty = 1, UnitPrice = 1 }];
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CreateAsync(bad)));   // variant lạ
        bad.Lines = [];
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CreateAsync(bad)));
        bad = PoDto(partner.PartnerId);
        bad.WarehouseId = 999;
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CreateAsync(bad)));

        // Kho chưa thấy PO nháp
        app.ActAs(StaffWh1, "Warehouse");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Orders(sp).GetForReceivingAsync(po.PurchaseOrderId)));
        app.ActAs(AdminId, "Admin");

        await app.RunAsync(sp => Orders(sp).IssueAsync(po.PurchaseOrderId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).UpdateDraftAsync(po.PurchaseOrderId, PoDto(partner.PartnerId))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).IssueAsync(po.PurchaseOrderId)));
    }

    [Fact]
    public async Task Receiving_in_batches_posts_good_units_to_stock_hides_prices_and_holds_excess_for_approval()
    {
        await using var app = await NewAppAsync();
        var partner = await PartnerAsync(app);
        var po = await app.RunAsync(sp => Orders(sp).CreateAsync(PoDto(partner.PartnerId)));
        await app.RunAsync(sp => Orders(sp).IssueAsync(po.PurchaseOrderId));
        var line1 = po.Lines.Single(x => x.ProductVariantId == 1).LineId;
        var line3 = po.Lines.Single(x => x.ProductVariantId == 3).LineId;
        var stock1Before = await OnHandAsync(app, 1, 1);
        var stock3Before = await OnHandAsync(app, 3, 1);

        // Kho khác không nhận / không xem được
        app.ActAs(StaffWh2, "Warehouse");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId,
            new CreateGoodsReceiptDto { Lines = [new() { PurchaseOrderLineId = line1, DeliveredQty = 1 }] })));
        Assert.Empty((await app.RunAsync(sp => Orders(sp).QueryForReceivingAsync(new PurchaseOrderQueryDto()))).Items);

        // Nhân viên kho nhận: thấy PO, không thấy giá
        app.ActAs(StaffWh1, "Warehouse");
        var forStaff = await app.RunAsync(sp => Orders(sp).GetForReceivingAsync(po.PurchaseOrderId));
        Assert.Null(forStaff.GrandTotal);
        Assert.All(forStaff.Lines, x => Assert.Null(x.UnitPrice));
        Assert.Single((await app.RunAsync(sp => Orders(sp).QueryForReceivingAsync(new PurchaseOrderQueryDto()))).Items);

        // Đợt 1: dòng 1 giao 6, hỏng 1 → 5 vào kho; hàng hỏng cần lý do
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId,
            new CreateGoodsReceiptDto { Lines = [new() { PurchaseOrderLineId = line1, DeliveredQty = 6, RejectedQty = 1 }] })));
        var first = new CreateGoodsReceiptDto
        {
            IdempotencyKey = "nhan-1", DeliveryNoteNo = "PGH-001",
            Lines = [new() { PurchaseOrderLineId = line1, DeliveredQty = 6, RejectedQty = 1, RejectReason = "Móp hộp" }]
        };
        var receipt1 = await app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId, first));
        Assert.Equal((1, 5, 1, 0), (receipt1.Number, receipt1.Lines[0].AcceptedQty, receipt1.Lines[0].RejectedQty, receipt1.Lines[0].ExcessQty));
        Assert.Equal(stock1Before + 5, await OnHandAsync(app, 1, 1));

        // Gửi lại cùng khóa: cùng phiếu, không nhập kho lần 2
        var again = await app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId, first));
        Assert.Equal(receipt1.ReceiptId, again.ReceiptId);
        Assert.Equal(stock1Before + 5, await OnHandAsync(app, 1, 1));

        await using (var db = app.CreateDbContext())
        {
            var tx = await db.Set<InventoryTransaction>().AsNoTracking().SingleAsync(x => x.GoodsReceiptLineId == receipt1.Lines[0].ReceiptLineId);
            Assert.Equal((InventorySourceType.PurchaseOrder, 5), (tx.SourceType, tx.Quantity));
            Assert.Contains(po.Code, tx.Reason);
        }

        // "Đang về": dòng 1 còn 5, dòng 3 còn 4
        var incoming = await app.RunAsync(sp => Orders(sp).GetIncomingAsync(null));
        Assert.Equal(5, incoming.Single(x => x.ProductVariantId == 1 && x.WarehouseId == 1).IncomingQty);
        Assert.Equal(4, incoming.Single(x => x.ProductVariantId == 3).IncomingQty);

        // Đợt 2: dòng 1 giao 8 (còn 5) → 5 vào kho, 3 vượt chờ duyệt; dòng 3 giao đủ 4
        var receipt2 = await app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId, new CreateGoodsReceiptDto
        {
            Lines = [new() { PurchaseOrderLineId = line1, DeliveredQty = 8 }, new() { PurchaseOrderLineId = line3, DeliveredQty = 4 }]
        }));
        var excessLine = receipt2.Lines.Single(x => x.PurchaseOrderLineId == line1);
        Assert.Equal((5, 3, ExcessStatus.Pending), (excessLine.AcceptedQty, excessLine.ExcessQty, excessLine.ExcessStatus));
        Assert.Equal(stock1Before + 10, await OnHandAsync(app, 1, 1));
        Assert.Equal(stock3Before + 4, await OnHandAsync(app, 3, 1));

        // Kho không tự duyệt phần vượt; Admin thấy giá + đang chờ duyệt, chưa đóng được
        app.ActAs(AdminId, "Admin");
        var admin = await app.RunAsync(sp => Orders(sp).GetAsync(po.PurchaseOrderId));
        Assert.Equal(PurchaseOrderStatus.Received, admin.Status);
        Assert.True(admin.HasPendingExcess);
        Assert.NotNull(admin.Lines[0].UnitPrice);

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).DecideExcessAsync(excessLine.ReceiptLineId, true, " ")));
        var approved = await app.RunAsync(sp => Orders(sp).DecideExcessAsync(excessLine.ReceiptLineId, true, "Ngoại lệ: NCC tặng thêm, đã thỏa thuận"));
        Assert.False(approved.HasPendingExcess);
        Assert.Equal(13, approved.Lines.Single(x => x.LineId == line1).ReceivedQty);
        Assert.Equal(stock1Before + 13, await OnHandAsync(app, 1, 1));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).DecideExcessAsync(excessLine.ReceiptLineId, true, "lần 2")));

        // PO đã nhận đủ: không nhận thêm
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId,
            new CreateGoodsReceiptDto { Lines = [new() { PurchaseOrderLineId = line3, DeliveredQty = 1 }] })));
    }

    [Fact]
    public async Task Rejected_excess_stays_out_of_stock_and_short_closure_or_cancel_need_a_reason()
    {
        await using var app = await NewAppAsync();
        var partner = await PartnerAsync(app);
        var dto = PoDto(partner.PartnerId);
        dto.Lines = [new() { ProductVariantId = 1, OrderedQty = 2, UnitPrice = 10_000 }, new() { ProductVariantId = 3, OrderedQty = 5, UnitPrice = 10_000 }];
        var po = await app.RunAsync(sp => Orders(sp).CreateAsync(dto));
        await app.RunAsync(sp => Orders(sp).IssueAsync(po.PurchaseOrderId));
        var line1 = po.Lines.Single(x => x.ProductVariantId == 1).LineId;
        var line3 = po.Lines.Single(x => x.ProductVariantId == 3).LineId;
        var before = await OnHandAsync(app, 1, 1);

        // Admin cũng nhận hàng được (quyết định 4)
        var receipt = await app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId,
            new CreateGoodsReceiptDto { Lines = [new() { PurchaseOrderLineId = line1, DeliveredQty = 4 }] }));
        var line = Assert.Single(receipt.Lines);
        Assert.Equal((2, 2), (line.AcceptedQty, line.ExcessQty));

        var rejected = await app.RunAsync(sp => Orders(sp).DecideExcessAsync(line.ReceiptLineId, false, "Trả lại NCC phần dư"));
        Assert.Equal(2, rejected.Lines.Single(x => x.LineId == line1).ReceivedQty);
        Assert.Equal(before + 2, await OnHandAsync(app, 1, 1));

        // Điều chỉnh số đặt: không nhỏ hơn đã nhận
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).ChangeOrderedQtyAsync(po.PurchaseOrderId, line1, 1)));
        var adjusted = await app.RunAsync(sp => Orders(sp).ChangeOrderedQtyAsync(po.PurchaseOrderId, line3, 3));
        Assert.Equal(3, adjusted.Lines.Single(x => x.LineId == line3).OrderedQty);

        // Đã nhận một phần: không hủy được, đóng thiếu cần lý do
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CancelAsync(po.PurchaseOrderId, "đổi ý")));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CloseShortAsync(po.PurchaseOrderId, "")));
        var closed = await app.RunAsync(sp => Orders(sp).CloseShortAsync(po.PurchaseOrderId, "NCC hết hàng, thỏa thuận đóng"));
        Assert.Equal(PurchaseOrderStatus.ClosedShort, closed.Status);
        Assert.NotNull(closed.ClosedAt);
        Assert.Empty(await app.RunAsync(sp => Orders(sp).GetIncomingAsync(3)));   // đóng rồi thì không còn "đang về"
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId,
            new CreateGoodsReceiptDto { Lines = [new() { PurchaseOrderLineId = line3, DeliveredQty = 1 }] })));

        // PO chưa nhận gì hủy được
        var other = await app.RunAsync(sp => Orders(sp).CreateAsync(PoDto(partner.PartnerId)));
        var cancelled = await app.RunAsync(sp => Orders(sp).CancelAsync(other.PurchaseOrderId, "Đặt nhầm"));
        Assert.Equal(PurchaseOrderStatus.Cancelled, cancelled.Status);
        var list = await app.RunAsync(sp => Orders(sp).QueryAsync(new PurchaseOrderQueryDto { Status = PurchaseOrderStatus.Cancelled }));
        Assert.Equal(other.PurchaseOrderId, Assert.Single(list.Items).PurchaseOrderId);
    }

    [Fact]
    public async Task Manual_receipts_record_their_source_and_cannot_pretend_to_be_a_po()
    {
        await using var app = await NewAppAsync();
        IInventoryService Inventory(IServiceProvider sp) => sp.GetRequiredService<IInventoryService>();

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto
            { ProductVariantID = 1, WarehouseID = 1, ReceivedProductQuantity = 1, SourceType = InventorySourceType.Other })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto
            { ProductVariantID = 1, WarehouseID = 1, ReceivedProductQuantity = 1, SourceType = InventorySourceType.PurchaseOrder })));

        await app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto
            { ProductVariantID = 1, WarehouseID = 1, ReceivedProductQuantity = 2, SourceType = InventorySourceType.Gift, Note = "Được tặng, bán lại" }));
        await using var db = app.CreateDbContext();
        var tx = await db.Set<InventoryTransaction>().AsNoTracking().OrderByDescending(x => x.Id).FirstAsync();
        Assert.Equal((InventorySourceType.Gift, "Được tặng, bán lại", 2), (tx.SourceType, tx.Reason, tx.Quantity));
    }
}
