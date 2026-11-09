using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Inventory;

// s15v (user 2026-10-28, design/stock-transfers.md T1–T9): điều chuyển kho (đề xuất → Admin duyệt giữ hàng → kho đi xuất →
// kho đến nhận theo thực tế → thiếu thì Admin xử lý), yêu cầu bổ sung hàng (PO / điều chuyển gắn yêu cầu), ngưỡng tồn theo
// variant / sản phẩm / mặc định, cảnh báo bật / tắt riêng.
public partial class StockTransferTests
{
    private const int AdminId = 1;
    private const int Variant = 1;

    private static IStockTransferService Transfers(IServiceProvider sp) => sp.GetRequiredService<IStockTransferService>();
    private static IReplenishmentService Replenishment(IServiceProvider sp) => sp.GetRequiredService<IReplenishmentService>();
    private static IStockLevelService Levels(IServiceProvider sp) => sp.GetRequiredService<IStockLevelService>();

    private static async Task<int> WarehouseStaffAsync(AppHarness app, string name, int warehouseId)
    {
        var id = await TestUsers.AddStaffAsync(app, name, "Warehouse");
        await using var db = app.CreateDbContext();
        db.Add(new UserWarehouse { UserId = id, WarehouseId = warehouseId, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return id;
    }

    private static async Task<(int OnHand, int Reserved)> StockAsync(AppHarness app, int warehouseId, int variantId = Variant)
    {
        await using var db = app.CreateDbContext();
        var stock = await db.Set<Stock>().AsNoTracking().SingleOrDefaultAsync(x => x.WarehouseID == warehouseId && x.ProductVariantID == variantId);
        return (stock?.OnHand ?? 0, stock?.ReservedQuantity ?? 0);
    }

    private static StockTransferCreateDto Request(int quantity, int from = 1, int to = 2, int? requestId = null) => new()
    {
        FromWarehouseId = from, ToWarehouseId = to, Reason = "Cửa hàng sắp hết", ReplenishmentRequestId = requestId,
        Lines = [new StockTransferLineInputDto { ProductVariantId = Variant, Quantity = quantity }]
    };

    // Màn chi tiết lấy nút xuất / nhận / vận đơn từ cờ này: cùng IStockOperators với thao tác; Admin không được phân công → false
    [Fact]
    public async Task Detail_tells_the_viewer_which_side_of_the_transfer_they_operate()
    {
        await using var app = new AppHarness();
        var w1 = await WarehouseStaffAsync(app, "w1_flags", 1);
        var w2 = await WarehouseStaffAsync(app, "w2_flags", 2);
        app.ActAs(AdminId, "Admin");
        var id = (await app.RunAsync(sp => Transfers(sp).CreateAsync(Request(1)))).TransferId;

        var asAdmin = await app.RunAsync(sp => Transfers(sp).GetAsync(id));
        Assert.Equal((false, false), (asAdmin.CanOperateFrom, asAdmin.CanOperateTo));
        app.ActAs(w1, "Warehouse");
        var asFrom = await app.RunAsync(sp => Transfers(sp).GetAsync(id));
        Assert.Equal((true, false), (asFrom.CanOperateFrom, asFrom.CanOperateTo));
        app.ActAs(w2, "Warehouse");
        var asTo = await app.RunAsync(sp => Transfers(sp).GetAsync(id));
        Assert.Equal((false, true), (asTo.CanOperateFrom, asTo.CanOperateTo));
    }

    [Fact]
    public async Task Transfer_is_approved_by_admin_reserved_shipped_and_received_with_every_step_recorded()
    {
        await using var app = new AppHarness();
        var w1 = await WarehouseStaffAsync(app, "w1_staff", 1);
        var w2 = await WarehouseStaffAsync(app, "w2_staff", 2);
        var (from0, to0) = (await StockAsync(app, 1), await StockAsync(app, 2));

        // Khách không đề xuất được; nhân viên kho đến đề xuất được
        app.ActAs(3, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Transfers(sp).CreateAsync(Request(2))));
        app.ActAs(w2, "Warehouse");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Transfers(sp).CreateAsync(Request(2, from: 2, to: 2))));
        var created = await app.RunAsync(sp => Transfers(sp).CreateAsync(Request(2)));
        Assert.Equal((StockTransferStatus.Requested, $"DC{created.TransferId:D6}"), (created.Status, created.Code));
        var id = created.TransferId;

        // Chỉ Admin duyệt; duyệt = giữ hàng ở kho đi
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Transfers(sp).ApproveAsync(id, new StockTransferNoteDto())));
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => Transfers(sp).ApproveAsync(id, new StockTransferNoteDto { Note = "OK" }));
        Assert.Equal((from0.OnHand, from0.Reserved + 2), await StockAsync(app, 1));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Transfers(sp).ApproveAsync(id, new StockTransferNoteDto())));

        // Kho đến không xuất được; kho đi xuất → trừ tồn, hàng đang chuyển
        app.ActAs(w2, "Warehouse");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Transfers(sp).ShipAsync(id, new StockTransferShipDto())));
        app.ActAs(w1, "Warehouse");
        var shipped = await app.RunAsync(sp => Transfers(sp).ShipAsync(id, new StockTransferShipDto { ShippingNote = "Xe 51A-123, anh Bình" }));
        Assert.Equal((StockTransferStatus.Shipped, 2), (shipped.Status, Assert.Single(shipped.Lines).InTransitQuantity));
        Assert.Equal((from0.OnHand - 2, from0.Reserved), await StockAsync(app, 1));

        // Kho đến nhận 1 (còn về sau), rồi 1 nữa → hoàn tất; nhận vượt → 400
        app.ActAs(w2, "Warehouse");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Transfers(sp).ReceiveAsync(id,
            new StockTransferReceiveDto { Lines = [new() { ProductVariantId = Variant, Quantity = 3 }] })));
        var partial = await app.RunAsync(sp => Transfers(sp).ReceiveAsync(id, new StockTransferReceiveDto { Lines = [new() { ProductVariantId = Variant, Quantity = 1 }], Final = false }));
        Assert.Equal(StockTransferStatus.Shipped, partial.Status);
        var done = await app.RunAsync(sp => Transfers(sp).ReceiveAsync(id, new StockTransferReceiveDto { Lines = [new() { ProductVariantId = Variant, Quantity = 1 }] }));
        Assert.Equal(StockTransferStatus.Completed, done.Status);
        Assert.Equal(to0.OnHand + 2, (await StockAsync(app, 2)).OnHand);
        Assert.Equal([StockTransferAction.Requested, StockTransferAction.Approved, StockTransferAction.Shipped, StockTransferAction.Received,
            StockTransferAction.Completed, StockTransferAction.Received], done.Events.Select(x => x.Action));

        await using var db = app.CreateDbContext();
        var ledger = await db.Set<InventoryTransaction>().AsNoTracking().Where(x => x.StockTransferId == id).ToListAsync();
        Assert.Equal((1, 2), (ledger.Count(x => x.Type == InventoryTransactionType.TransferOut), ledger.Count(x => x.Type == InventoryTransactionType.TransferIn)));
        Assert.All(ledger, x => Assert.Equal(InventorySourceType.Transfer, x.SourceType));
    }

    [Fact]
    public async Task Short_receipt_becomes_a_discrepancy_resolved_by_admin_and_cancel_or_shortage_never_reserves()
    {
        await using var app = new AppHarness();
        var w1 = await WarehouseStaffAsync(app, "w1_staff", 1);
        var w2 = await WarehouseStaffAsync(app, "w2_staff", 2);
        var from0 = await StockAsync(app, 1);

        // Không đủ hàng bán được ở kho đi → 409, không giữ gì
        app.ActAs(AdminId, "Admin");
        var tooMany = await app.RunAsync(sp => Transfers(sp).CreateAsync(Request(from0.OnHand - from0.Reserved + 1)));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Transfers(sp).ApproveAsync(tooMany.TransferId, new StockTransferNoteDto())));
        Assert.Equal(from0, await StockAsync(app, 1));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Transfers(sp).RejectAsync(tooMany.TransferId, new StockTransferNoteDto())));
        Assert.Equal(StockTransferStatus.Rejected, (await app.RunAsync(sp => Transfers(sp).RejectAsync(tooMany.TransferId, new StockTransferNoteDto { Note = "Không đủ hàng" }))).Status);

        // Duyệt rồi Admin hủy → nhả hàng giữ; người khác không hủy được phiếu chưa duyệt của người đề xuất
        var cancelled = await app.RunAsync(sp => Transfers(sp).CreateAsync(Request(1)));
        await app.RunAsync(sp => Transfers(sp).ApproveAsync(cancelled.TransferId, new StockTransferNoteDto()));
        await app.RunAsync(sp => Transfers(sp).CancelAsync(cancelled.TransferId, new StockTransferNoteDto { Note = "Đổi kế hoạch" }));
        Assert.Equal(from0, await StockAsync(app, 1));
        app.ActAs(w2, "Warehouse");
        var mine = await app.RunAsync(sp => Transfers(sp).CreateAsync(Request(1)));
        app.ActAs(w1, "Warehouse");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Transfers(sp).CancelAsync(mine.TransferId, new StockTransferNoteDto { Note = "x" })));

        // Xuất 2, kho đến chốt nhận 1 → Discrepancy → Admin ghi mất 1 → Completed
        app.ActAs(AdminId, "Admin");
        var t = await app.RunAsync(sp => Transfers(sp).CreateAsync(Request(2)));
        await app.RunAsync(sp => Transfers(sp).ApproveAsync(t.TransferId, new StockTransferNoteDto()));
        app.ActAs(w1, "Warehouse");
        await app.RunAsync(sp => Transfers(sp).ShipAsync(t.TransferId, new StockTransferShipDto()));
        app.ActAs(w2, "Warehouse");
        var short1 = await app.RunAsync(sp => Transfers(sp).ReceiveAsync(t.TransferId, new StockTransferReceiveDto { Lines = [new() { ProductVariantId = Variant, Quantity = 1 }] }));
        Assert.Equal(StockTransferStatus.Discrepancy, short1.Status);
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Transfers(sp).ResolveAsync(t.TransferId,
            new StockTransferResolveDto { Reason = "Vỡ", Lines = [new() { ProductVariantId = Variant, LostQuantity = 1 }] })));
        app.ActAs(AdminId, "Admin");
        var resolved = await app.RunAsync(sp => Transfers(sp).ResolveAsync(t.TransferId,
            new StockTransferResolveDto { Reason = "Vỡ khi vận chuyển", Lines = [new() { ProductVariantId = Variant, LostQuantity = 1 }] }));
        Assert.Equal((StockTransferStatus.Completed, 1, 0), (resolved.Status, Assert.Single(resolved.Lines).LostQuantity, resolved.Lines[0].InTransitQuantity));
        Assert.Equal((from0.OnHand - 2, from0.Reserved), await StockAsync(app, 1));
    }

    // Live check s15v: khóa = id người dùng, không được là IDENTITY (SQLite của harness không bắt được, SQL Server lỗi 500)
    [Fact]
    public async Task Alert_preference_key_is_the_user_id_not_generated()
    {
        await using var app = new AppHarness();
        await using var db = app.CreateDbContext();
        var key = db.Model.FindEntityType(typeof(LowStockAlertPreference))!.FindProperty(nameof(LowStockAlertPreference.UserId))!;
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, key.ValueGenerated);
    }

    [Fact]
    public void Rules()
    {
        var points = new List<StockReorderPoint>
        {
            new() { ProductId = 7, MinQuantity = 4 },
            new() { WarehouseId = 1, ProductId = 7, MinQuantity = 6 },
            new() { ProductVariantId = 3, MinQuantity = 8 }
        };
        Assert.Equal((6, "WarehouseProduct"), ReorderPointRules.Resolve(1, 2, 7, points, 5));
        Assert.Equal((4, "Product"), ReorderPointRules.Resolve(2, 2, 7, points, 5));
        Assert.Equal((8, "Variant"), ReorderPointRules.Resolve(1, 3, 7, points, 5));
        Assert.Equal((5, "Default"), ReorderPointRules.Resolve(1, 9, 9, points, 5));
        Assert.False(ReorderPointRules.IsLow(0, 0));
        Assert.True(ReorderPointRules.IsLow(5, 5));
        Assert.Equal(ReplenishmentFulfillment.Partial, ReplenishmentRules.Fulfillment([(3, 1), (2, 0)]));
        Assert.Equal(ReplenishmentFulfillment.Full, ReplenishmentRules.Fulfillment([(3, 3)]));
        Assert.Equal(1, StockTransferRules.InTransit(new StockTransferLine { ShippedQuantity = 3, ReceivedQuantity = 1, LostQuantity = 1 }));
        Assert.Throws<BadRequestException>(() => StockTransferRules.Lines([new() { ProductVariantId = 1, Quantity = 1 }, new() { ProductVariantId = 1, Quantity = 2 }]));
    }
}
