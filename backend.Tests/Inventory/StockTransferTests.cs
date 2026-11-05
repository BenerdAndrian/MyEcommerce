using backend.Tests.Infrastructure;
using backend.Tests.Stores;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Inventory;

// s15v (user 2026-10-28, design/stock-transfers.md T1–T9): điều chuyển kho (đề xuất → Admin duyệt giữ hàng → kho đi xuất →
// kho đến nhận theo thực tế → thiếu thì Admin xử lý), yêu cầu bổ sung hàng (PO / điều chuyển gắn yêu cầu), ngưỡng tồn theo
// variant / sản phẩm / mặc định, cảnh báo bật / tắt riêng.
public class StockTransferTests
{
    private const int AdminId = 1;
    private const int Variant = 1;

    private static IStockTransferService Transfers(IServiceProvider sp) => sp.GetRequiredService<IStockTransferService>();
    private static IReplenishmentService Replenishment(IServiceProvider sp) => sp.GetRequiredService<IReplenishmentService>();
    private static IStockLevelService Levels(IServiceProvider sp) => sp.GetRequiredService<IStockLevelService>();

    private static async Task<int> WarehouseStaffAsync(AppHarness app, string name, int warehouseId)
    {
        var id = await PosReturnTests.AddStaffAsync(app, name, "Warehouse");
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

    [Fact]
    public async Task Store_manager_requests_replenishment_and_admin_fulfils_it_with_a_transfer()
    {
        await using var app = new AppHarness();
        var store = await PosReturnTests.StoreAsync(app, "HN", 2, 0m);
        var w1 = await WarehouseStaffAsync(app, "w1_staff", 1);

        // Quản lý cửa hàng xin cho kho cửa hàng mình (kho 2), không xin cho kho khác
        app.ActAs(store.Manager, "Customer", "StoreManager");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Replenishment(sp).CreateAsync(new ReplenishmentCreateDto
        {
            WarehouseId = 1, Reason = ReplenishmentReason.LowStock, Lines = [new() { ProductVariantId = Variant, Quantity = 3 }]
        })));
        var request = await app.RunAsync(sp => Replenishment(sp).CreateAsync(new ReplenishmentCreateDto
        {
            WarehouseId = 2, Reason = ReplenishmentReason.OutOfStock, Note = "Khách hỏi nhiều", Lines = [new() { ProductVariantId = Variant, Quantity = 3 }]
        }));
        Assert.Equal((ReplenishmentStatus.Submitted, ReplenishmentFulfillment.None), (request.Status, request.Fulfillment));

        // Chưa duyệt → không gắn điều chuyển; quản lý không duyệt được
        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Transfers(sp).CreateAsync(Request(3, requestId: request.RequestId))));
        app.ActAs(store.Manager, "Customer", "StoreManager");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Replenishment(sp).ApproveAsync(request.RequestId, new ReplenishmentDecisionDto())));
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => Replenishment(sp).ApproveAsync(request.RequestId, new ReplenishmentDecisionDto { Note = "Chuyển từ kho tổng" }));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Transfers(sp).CreateAsync(Request(3, from: 2, to: 1, requestId: request.RequestId))));

        // PO gắn yêu cầu phải nhận đúng kho xin
        int partnerId;
        await using (var db = app.CreateDbContext())
        {
            var partner = new Partner { Code = "NCC1", Name = "Nhà cung cấp", IsActive = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            db.Add(partner);
            await db.SaveChangesAsync();
            partnerId = partner.Id;
        }
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IPurchaseOrderService>().CreateAsync(new PurchaseOrderUpsertDto
        {
            PartnerId = partnerId, WarehouseId = 1, ReplenishmentRequestId = request.RequestId,
            Lines = [new PurchaseOrderLineInputDto { ProductVariantId = Variant, OrderedQty = 3, UnitPrice = 1000m }]
        })));
        var po = await app.RunAsync(sp => sp.GetRequiredService<IPurchaseOrderService>().CreateAsync(new PurchaseOrderUpsertDto
        {
            PartnerId = partnerId, WarehouseId = 2, ReplenishmentRequestId = request.RequestId,
            Lines = [new PurchaseOrderLineInputDto { ProductVariantId = Variant, OrderedQty = 3, UnitPrice = 1000m }]
        }));
        Assert.Equal(request.RequestId, po.ReplenishmentRequestId);

        // Nhà cung cấp chưa giao kịp → điều chuyển từ kho 1 đáp ứng yêu cầu
        var transfer = await app.RunAsync(sp => Transfers(sp).CreateAsync(Request(3, requestId: request.RequestId)));
        await app.RunAsync(sp => Transfers(sp).ApproveAsync(transfer.TransferId, new StockTransferNoteDto()));
        app.ActAs(w1, "Warehouse");
        await app.RunAsync(sp => Transfers(sp).ShipAsync(transfer.TransferId, new StockTransferShipDto()));
        app.ActAs(store.Manager, "Customer", "StoreManager");
        var incoming = await app.RunAsync(sp => Replenishment(sp).GetAsync(request.RequestId));
        Assert.Equal(3, Assert.Single(incoming.Lines).IncomingQuantity);
        // Quản lý cửa hàng nhận hàng vào kho cửa hàng mình
        await app.RunAsync(sp => Transfers(sp).ReceiveAsync(transfer.TransferId, new StockTransferReceiveDto { Lines = [new() { ProductVariantId = Variant, Quantity = 3 }] }));
        var fulfilled = await app.RunAsync(sp => Replenishment(sp).GetAsync(request.RequestId));
        Assert.Equal((ReplenishmentFulfillment.Full, 3), (fulfilled.Fulfillment, fulfilled.Lines[0].ReceivedQuantity));
        Assert.Equal([transfer.TransferId], fulfilled.TransferIds);
        Assert.Equal([po.PurchaseOrderId], fulfilled.PurchaseOrderIds);
        Assert.Single(await app.RunAsync(sp => Replenishment(sp).QueryAsync(new ReplenishmentQueryDto())));
    }

    [Fact]
    public async Task Reorder_points_resolve_per_variant_product_and_default_and_alerts_toggle_independently()
    {
        await using var app = new AppHarness();
        var store = await PosReturnTests.StoreAsync(app, "HN", 2, 0m);
        int productId;
        await using (var db = app.CreateDbContext())
            productId = await db.Set<ProductVariants>().Where(x => x.Id == Variant).Select(x => x.ProductID).SingleAsync();
        var available = (await StockAsync(app, 1)).OnHand - (await StockAsync(app, 1)).Reserved;

        // Ngưỡng sản phẩm (mọi kho) → variant (mọi kho) ghi đè → kho + variant = 0 tắt cho kho đó
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => Levels(sp).UpsertReorderPointAsync(new ReorderPointUpsertDto { ProductId = productId, MinQuantity = available + 10 }));
        var byProduct = (await app.RunAsync(sp => Levels(sp).GetLowStockAsync(1))).Single(x => x.ProductVariantId == Variant);
        Assert.Equal(("Product", available + 10), (byProduct.MinSource, byProduct.MinQuantity));
        await app.RunAsync(sp => Levels(sp).UpsertReorderPointAsync(new ReorderPointUpsertDto { ProductVariantId = Variant, MinQuantity = available }));
        Assert.Equal("Variant", (await app.RunAsync(sp => Levels(sp).GetLowStockAsync(1))).Single(x => x.ProductVariantId == Variant).MinSource);
        var off = await app.RunAsync(sp => Levels(sp).UpsertReorderPointAsync(new ReorderPointUpsertDto { WarehouseId = 1, ProductVariantId = Variant, MinQuantity = 0 }));
        // Màn ngưỡng tồn: kèm tên kho / sản phẩm / SKU (cấp sản phẩm không có SKU, mọi kho không có tên kho)
        string sku, productName, warehouseName;
        await using (var db = app.CreateDbContext())
        {
            var v = await db.Set<ProductVariants>().Include(x => x.Product).SingleAsync(x => x.Id == Variant);
            (sku, productName) = (v.SKU, v.Product.ProductName);
            warehouseName = await db.Set<Warehouse>().Where(x => x.Id == 1).Select(x => x.WarehouseName).SingleAsync();
        }
        Assert.Equal((warehouseName, productName, sku), (off.WarehouseName, off.ProductName, off.Sku));
        var productPoint = (await app.RunAsync(sp => Levels(sp).GetReorderPointsAsync(null))).Single(x => x.ProductId == productId);
        Assert.Equal((null, productName, null), (productPoint.WarehouseName, productPoint.ProductName, productPoint.Sku));
        Assert.DoesNotContain(await app.RunAsync(sp => Levels(sp).GetLowStockAsync(1)), x => x.ProductVariantId == Variant);
        // Xóa ngưỡng kho → quay về ngưỡng variant
        await app.RunAsync(sp => Levels(sp).DeleteReorderPointAsync(off.ReorderPointId));
        Assert.Contains(await app.RunAsync(sp => Levels(sp).GetLowStockAsync(1)), x => x.ProductVariantId == Variant);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Levels(sp).UpsertReorderPointAsync(new ReorderPointUpsertDto { ProductId = productId, ProductVariantId = Variant, MinQuantity = 1 })));

        // Quản lý cửa hàng: đặt cho kho mình được, mọi kho / kho khác → 403; chỉ thấy kho mình
        app.ActAs(store.Manager, "Customer", "StoreManager");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Levels(sp).UpsertReorderPointAsync(new ReorderPointUpsertDto { ProductVariantId = Variant, MinQuantity = 1 })));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Levels(sp).UpsertReorderPointAsync(new ReorderPointUpsertDto { WarehouseId = 1, ProductVariantId = Variant, MinQuantity = 1 })));
        await app.RunAsync(sp => Levels(sp).UpsertReorderPointAsync(new ReorderPointUpsertDto { WarehouseId = 2, ProductVariantId = Variant, MinQuantity = 100_000 }));
        Assert.All(await app.RunAsync(sp => Levels(sp).GetLowStockAsync(null)), x => Assert.Equal(2, x.WarehouseId));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Levels(sp).GetLowStockAsync(1)));
        // Gợi ý bổ sung từ hàng dưới ngưỡng
        Assert.Contains(await app.RunAsync(sp => Replenishment(sp).SuggestAsync(2)),
            x => x.ProductVariantId == Variant && x.SuggestedQuantity > 0 && x.Sku == sku && x.ProductName == productName);

        // Báo cáo thống kê: không truyền ngưỡng = ngưỡng cấu hình; truyền = lọc nhanh
        app.ActAs(AdminId, "Admin");
        var report = await app.RunAsync(sp => sp.GetRequiredService<IStatisticsService>().GetLowStockAsync(new LowStockQueryDto { WarehouseId = 1 }));
        Assert.Contains(report, x => x.ProductVariantId == Variant);
        Assert.DoesNotContain(await app.RunAsync(sp => sp.GetRequiredService<IStatisticsService>().GetLowStockAsync(new LowStockQueryDto { WarehouseId = 1, Threshold = 0 })),
            x => x.ProductVariantId == Variant && x.Available > 0);

        // Cảnh báo: người dùng tự tắt (danh sách vẫn xem được), hệ thống nhắc 1 lần / ngày / kho, tắt chung → không nhắc
        app.ActAs(store.Manager, "Customer", "StoreManager");
        Assert.True((await app.RunAsync(sp => Levels(sp).GetMyAlertSettingAsync())).Enabled);
        Assert.False((await app.RunAsync(sp => Levels(sp).SetMyAlertSettingAsync(false))).Enabled);
        Assert.NotEmpty(await app.RunAsync(sp => Levels(sp).GetLowStockAsync(null)));
        Assert.True(await app.RunAsync(sp => Levels(sp).SendDailyAlertsAsync()) > 0);
        Assert.Equal(0, await app.RunAsync(sp => Levels(sp).SendDailyAlertsAsync()));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using (var db = app.CreateDbContext())
        {
            var alerted = await db.Set<UserNotification>().AsNoTracking().Include(x => x.Notification)
                .Where(x => x.Notification.NotificationType == NotificationTypes.LowStockAlert).Select(x => x.UserId).ToListAsync();
            Assert.Contains(AdminId, alerted);
            Assert.DoesNotContain(store.Manager, alerted);   // đã tự tắt
            db.Set<LowStockAlertLog>().RemoveRange(db.Set<LowStockAlertLog>());
            await db.SaveChangesAsync();
        }
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.InventoryLowStockAlertsEnabled, 0, "Tắt cảnh báo"));
        Assert.Equal(0, await app.RunAsync(sp => Levels(sp).SendDailyAlertsAsync()));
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
