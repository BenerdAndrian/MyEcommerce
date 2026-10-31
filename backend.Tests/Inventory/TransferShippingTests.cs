using backend.Tests.Infrastructure;
using backend.Tests.Stores;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Inventory;

// s15v (user 2026-10-28): phiếu điều chuyển đi qua nhà vận chuyển (mua label như đơn hàng, provider kho đi bật cho tuyến)
// hoặc nội bộ. Chống mua trùng / mất label: giành quyền → ý định → gọi provider → lưu; lỗi mơ hồ → đối soát. Tracking của hãng
// tự ghi xuất khi lấy hàng, báo khi giao; kho đến vẫn xác nhận số thực nhận.
public class TransferShippingTests
{
    private const int AdminId = 1;
    private const int Variant = 1;

    private static ITransferShippingService Shipping(IServiceProvider sp) => sp.GetRequiredService<ITransferShippingService>();
    private static IStockTransferService Transfers(IServiceProvider sp) => sp.GetRequiredService<IStockTransferService>();

    private static readonly TransferRatesRequestDto OneParcel = new() { Parcels = [new() { Weight = 800, Length = 30, Width = 20, Height = 10 }] };

    private sealed record Setup(AppHarness App, int TransferId, int W1, int W2, (int OnHand, int Reserved) From0);

    private static async Task<Setup> ApprovedTransferAsync(int quantity = 2)
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        var w1 = await StaffAsync(app, "w1_staff", 1);
        var w2 = await StaffAsync(app, "w2_staff", 2);
        var from0 = await StockAsync(app, 1);
        app.ActAs(AdminId, "Admin");
        var transfer = await app.RunAsync(sp => Transfers(sp).CreateAsync(new StockTransferCreateDto
        {
            FromWarehouseId = 1, ToWarehouseId = 2, Lines = [new() { ProductVariantId = Variant, Quantity = quantity }]
        }));
        await app.RunAsync(sp => Transfers(sp).ApproveAsync(transfer.TransferId, new StockTransferNoteDto()));
        return new Setup(app, transfer.TransferId, w1, w2, from0);
    }

    private static async Task<int> StaffAsync(AppHarness app, string name, int warehouseId)
    {
        var id = await PosReturnTests.AddStaffAsync(app, name, "Warehouse");
        await using var db = app.CreateDbContext();
        db.Add(new UserWarehouse { UserId = id, WarehouseId = warehouseId, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return id;
    }

    private static async Task<(int OnHand, int Reserved)> StockAsync(AppHarness app, int warehouseId)
    {
        await using var db = app.CreateDbContext();
        var stock = await db.Set<Stock>().AsNoTracking().SingleOrDefaultAsync(x => x.WarehouseID == warehouseId && x.ProductVariantID == Variant);
        return (stock?.OnHand ?? 0, stock?.ReservedQuantity ?? 0);
    }

    private static Task<bool> TrackAsync(AppHarness app, string code, ShipmentStatus status) =>
        app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = code, Status = status, OccurredAt = DateTime.UtcNow }, default));

    [Fact]
    public async Task Carrier_label_is_bought_for_the_route_and_tracking_ships_then_reports_delivery()
    {
        var (app, id, w1, w2, from0) = await ApprovedTransferAsync();
        await using var _ = app;

        // Kho đến không lấy giá được; kho đi lấy giá → rate của provider kho đi bật
        app.ActAs(w2, "Warehouse");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Shipping(sp).QuoteAsync(id, OneParcel)));
        app.ActAs(w1, "Warehouse");
        var quoted = await app.RunAsync(sp => Shipping(sp).QuoteAsync(id, OneParcel));
        Assert.Equal(TransferLabelStatus.Quoted, quoted.LabelStatus);
        Assert.NotEmpty(quoted.Rates);
        var parcel = Assert.Single(quoted.Parcels);
        Assert.Equal(800m, parcel.Weight);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Shipping(sp).BuyLabelAsync(id, new TransferBuyLabelDto { RateId = "nope" })));

        var bought = await app.RunAsync(sp => Shipping(sp).BuyLabelAsync(id, new TransferBuyLabelDto { RateId = quoted.Rates[0].RateId }));
        Assert.Equal(TransferLabelStatus.Purchased, bought.LabelStatus);
        var tracking = Assert.Single(bought.Parcels).TrackingCode!;
        Assert.NotNull(Assert.Single(bought.Parcels).LabelUrl);
        var request = Assert.Single(app.Carrier.BuyRequests);
        Assert.Equal($"DC{id:D6}", request.ExternalOrderId);
        Assert.Equal(2, Assert.Single(Assert.Single(request.Details!.Parcels).Items).Quantity);
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Shipping(sp).BuyLabelAsync(id, new TransferBuyLabelDto { RateId = quoted.Rates[0].RateId })));

        // Có label: không hủy phiếu được, không xuất thiếu
        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Transfers(sp).CancelAsync(id, new StockTransferNoteDto { Note = "x" })));
        app.ActAs(w1, "Warehouse");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Transfers(sp).ShipAsync(id, new StockTransferShipDto { Lines = [new() { ProductVariantId = Variant, Quantity = 1 }] })));

        // Hãng lấy hàng (tracking) → tự ghi xuất qua hãng, trừ tồn kho đi; sự kiện lặp bị bỏ qua
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.InTransit));
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.InTransit));
        app.ActAs(w2, "Warehouse");
        var shipped = await app.RunAsync(sp => Transfers(sp).GetAsync(id));
        Assert.Equal((StockTransferStatus.Shipped, (TransferShippingMode?)TransferShippingMode.Carrier), (shipped.Status, shipped.ShippingMode));
        Assert.Equal((from0.OnHand - 2, from0.Reserved), await StockAsync(app, 1));
        Assert.Single(shipped.Events, x => x.Action == StockTransferAction.CarrierPickedUp);

        // Hãng giao tới → báo kho đến; kho đến xác nhận số thực nhận → hoàn tất
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.Delivered));
        var delivered = await app.RunAsync(sp => Shipping(sp).GetAsync(id));
        Assert.NotNull(delivered.DeliveredAt);
        Assert.Equal(TransferParcelStatus.Delivered, Assert.Single(delivered.Parcels).Status);
        var done = await app.RunAsync(sp => Transfers(sp).ReceiveAsync(id, new StockTransferReceiveDto { Lines = [new() { ProductVariantId = Variant, Quantity = 2 }] }));
        Assert.Equal(StockTransferStatus.Completed, done.Status);
        Assert.Contains(done.Events, x => x.Action == StockTransferAction.LabelPurchased);
        Assert.Contains(done.Events, x => x.Action == StockTransferAction.CarrierDelivered);
        // Mã không thuộc phiếu nào → không nhận
        Assert.False(await TrackAsync(app, "UNKNOWN-TRACK", ShipmentStatus.Delivered));
    }

    // Live 2026-10-31 (GHN staging LYQNAT): app tắt lúc hãng lấy hàng; webhook đọc lại GHN → sự kiện đầu tiên đã là Delivered.
    // Trước đây PickedUpAt mãi NULL.
    [Fact]
    public async Task Delivered_as_the_first_carrier_event_also_records_the_pick_up()
    {
        var (app, id, w1, w2, from0) = await ApprovedTransferAsync();
        await using var _ = app;
        app.ActAs(w1, "Warehouse");
        var quoted = await app.RunAsync(sp => Shipping(sp).QuoteAsync(id, OneParcel));
        var tracking = Assert.Single((await app.RunAsync(sp => Shipping(sp).BuyLabelAsync(id, new TransferBuyLabelDto { RateId = quoted.Rates[0].RateId }))).Parcels).TrackingCode!;

        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.Delivered));

        app.ActAs(w2, "Warehouse");
        var shipment = await app.RunAsync(sp => Shipping(sp).GetAsync(id));
        Assert.NotNull(shipment.PickedUpAt);
        Assert.NotNull(shipment.DeliveredAt);
        var transfer = await app.RunAsync(sp => Transfers(sp).GetAsync(id));
        Assert.Equal(StockTransferStatus.Shipped, transfer.Status);
        Assert.Contains(transfer.Events, x => x.Action == StockTransferAction.CarrierDelivered);
        Assert.Equal((from0.OnHand - 2, from0.Reserved), await StockAsync(app, 1));   // xuất kho đi đúng một lần
    }

    [Fact]
    public async Task Voided_label_can_be_rebought_or_the_transfer_goes_internal()
    {
        var (app, id, w1, _, _) = await ApprovedTransferAsync();
        await using var _ = app;
        app.ActAs(w1, "Warehouse");
        var quoted = await app.RunAsync(sp => Shipping(sp).QuoteAsync(id, new TransferRatesRequestDto()));   // ước tính từ packaging spec
        Assert.NotEmpty(quoted.Parcels);
        await app.RunAsync(sp => Shipping(sp).BuyLabelAsync(id, new TransferBuyLabelDto { RateId = quoted.Rates[0].RateId }));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Shipping(sp).QuoteAsync(id, OneParcel)));

        var voided = await app.RunAsync(sp => Shipping(sp).VoidLabelAsync(id));
        Assert.Equal(TransferLabelStatus.Voided, voided.LabelStatus);
        Assert.Single(app.Carrier.VoidRequests);
        Assert.All(voided.Parcels, x => Assert.Null(x.TrackingCode));
        // Sau hủy phải lấy giá lại
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Shipping(sp).BuyLabelAsync(id, new TransferBuyLabelDto { RateId = quoted.Rates[0].RateId })));

        // Đi nội bộ: xuất bằng tay (không label) → ghi nội bộ
        var shipped = await app.RunAsync(sp => Transfers(sp).ShipAsync(id, new StockTransferShipDto { ShippingNote = "Xe công ty" }));
        Assert.Equal(TransferShippingMode.Internal, shipped.ShippingMode);
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Shipping(sp).QuoteAsync(id, OneParcel)));
    }

    [Fact]
    public async Task Ambiguous_purchase_is_held_for_reconcile_and_a_rejection_frees_the_claim()
    {
        var (app, id, w1, _, _) = await ApprovedTransferAsync();
        await using var _ = app;
        app.ActAs(w1, "Warehouse");

        // Provider từ chối rõ ràng (4xx) → Failed, mua lại được
        var quoted = await app.RunAsync(sp => Shipping(sp).QuoteAsync(id, OneParcel));
        app.Carrier.FailBuyWith = new HttpRequestException("bad", null, System.Net.HttpStatusCode.UnprocessableEntity);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Shipping(sp).BuyLabelAsync(id, new TransferBuyLabelDto { RateId = quoted.Rates[0].RateId })));
        Assert.Equal(TransferLabelStatus.Failed, (await app.RunAsync(sp => Shipping(sp).GetAsync(id))).LabelStatus);

        // Hãng đã bán nhưng mất kết nối → giữ PurchaseInProgress: không mua lại, không xuất; đối soát quá sớm → 409
        quoted = await app.RunAsync(sp => Shipping(sp).QuoteAsync(id, OneParcel));
        (app.Carrier.FailBuyWith, app.Carrier.FailAfterSelling) = (new TimeoutException("timeout"), true);
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Shipping(sp).BuyLabelAsync(id, new TransferBuyLabelDto { RateId = quoted.Rates[0].RateId })));
        (app.Carrier.FailBuyWith, app.Carrier.FailAfterSelling) = (null, false);
        Assert.Equal(TransferLabelStatus.PurchaseInProgress, (await app.RunAsync(sp => Shipping(sp).GetAsync(id))).LabelStatus);
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Shipping(sp).BuyLabelAsync(id, new TransferBuyLabelDto { RateId = quoted.Rates[0].RateId })));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Transfers(sp).ShipAsync(id, new StockTransferShipDto())));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Shipping(sp).ReconcileAsync(id)));

        await using (var db = app.CreateDbContext())
            await db.Set<StockTransferShipment>().Where(x => x.StockTransferId == id).ExecuteUpdateAsync(x => x.SetProperty(s => s.ClaimedAt, DateTime.UtcNow.AddMinutes(-5)));
        var reconciled = await app.RunAsync(sp => Shipping(sp).ReconcileAsync(id));
        Assert.Equal(TransferLabelStatus.Purchased, reconciled.LabelStatus);
        Assert.NotNull(Assert.Single(reconciled.Parcels).TrackingCode);
        Assert.Equal(2, app.Carrier.BuyRequests.Count);   // không gọi mua lần 3
    }

    [Fact]
    public void Rules()
    {
        Assert.Equal("STR7P3A11", TransferShippingRules.ParcelReference(7, 3, 11));
        Assert.Equal(TransferShippingMode.Internal, TransferShippingRules.ModeForShip(null));
        Assert.Equal(TransferShippingMode.Carrier, TransferShippingRules.ModeForShip(new StockTransferShipment { Status = TransferLabelStatus.Purchased }));
        Assert.Throws<ConflictException>(() => TransferShippingRules.ModeForShip(new StockTransferShipment { Status = TransferLabelStatus.PurchaseInProgress }));
        Assert.Equal(TransferShippingMode.Internal, TransferShippingRules.ModeForShip(new StockTransferShipment { Status = TransferLabelStatus.Voided }));
        Assert.True(TransferShippingRules.CanMove(TransferParcelStatus.LabelPurchased, TransferParcelStatus.InTransit));
        Assert.False(TransferShippingRules.CanMove(TransferParcelStatus.Delivered, TransferParcelStatus.InTransit));
        Assert.Equal(TransferParcelStatus.InTransit, TransferShippingRules.MapCarrierStatus(ShipmentStatus.PickedUp));
        Assert.Null(TransferShippingRules.MapCarrierStatus(ShipmentStatus.PickUpScheduled));
        Assert.Equal(TransferParcelStatus.Problem, TransferShippingRules.MapCarrierStatus(ShipmentStatus.Exception));   // mất / hỏng → báo như sự cố
        var stale = new StockTransferShipment { Status = TransferLabelStatus.Quoted, QuoteJson = "{}", QuotedAt = DateTime.UtcNow.AddHours(-1) };
        Assert.Throws<BadRequestException>(() => TransferShippingRules.EnsureQuoteFresh(stale, DateTime.UtcNow));
        Assert.Throws<BadRequestException>(() => TransferShippingRules.EnsureParcels([new() { Weight = 0, Length = 1, Width = 1, Height = 1 }]));
    }
}
