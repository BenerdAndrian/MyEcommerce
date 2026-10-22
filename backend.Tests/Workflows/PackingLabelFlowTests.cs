using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Coverage s15m (Fullfillments 78 %): chọn rate trước rồi mua label không truyền rateId, danh sách shipment cần
// mua lại label theo kho, đọc parcel/item, thay nội dung parcel (hàng bỏ ra về "chưa đóng gói"), sửa shipment
// trước khi mua label. Đơn thật qua checkout của harness; rate từ carrier giả (không gọi mạng).
public class PackingLabelFlowTests
{
    private const int WarehouseId = 1;

    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();

    private static Task<T> Run<T>(AppHarness app, Func<IPackingService, Task<T>> call) =>
        app.RunAsync(sp => call(Packing(sp)));

    private static Task<ShipmentManagementModelData> Select(AppHarness app, int shipmentId, string rateId) =>
        Run(app, p => p.SelectShippingRateAsync(shipmentId, rateId, default));

    private static async Task<OrderWarehouseShipment> ShipmentEntityAsync(AppHarness app, int shipmentId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<OrderWarehouseShipment>().AsNoTracking().SingleAsync(x => x.Id == shipmentId);
    }

    [Fact]
    public async Task Selected_rate_is_bought_when_buy_label_gets_no_rate_id()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var _ = r.App;
        var rates = await Run(r.App, p => p.GetRatesAsync(r.ShipmentId, default));
        var chosen = rates.AvailableRates!.Rates.OrderByDescending(x => x.Rate).First();   // không phải rate rẻ nhất

        await Assert.ThrowsAsync<BadRequestException>(() => Select(r.App, r.ShipmentId, " "));
        await Assert.ThrowsAsync<BadRequestException>(() => Select(r.App, r.ShipmentId, "rate_khong_ton_tai"));
        // Chưa chọn rate và không truyền rateId → không mua
        await Assert.ThrowsAsync<BadRequestException>(() => Run(r.App, p => p.BuyLabelAsync(r.ShipmentId, "", default)));
        Assert.Empty(r.App.Carrier.BuyRequests);

        await Select(r.App, r.ShipmentId, chosen.RateId);
        var selected = await ShipmentEntityAsync(r.App, r.ShipmentId);
        Assert.Equal(chosen.Carrier, selected.SelectedCarrier);
        Assert.Equal(chosen.Method, selected.SelectedShippingMethod);
        Assert.NotNull(selected.RateSelectedAt);

        var bought = await Run(r.App, p => p.BuyLabelAsync(r.ShipmentId, "", default));
        Assert.NotNull(bought.TrackingNumber);
        Assert.All(Assert.Single(r.App.Carrier.BuyRequests).Parcels, x => Assert.Equal(chosen.RateId, x.ExternalRateId));

        // Đã có label → không chọn rate / lấy rate nữa
        await Assert.ThrowsAsync<BadRequestException>(() => Select(r.App, r.ShipmentId, chosen.RateId));
    }

    [Fact]
    public async Task Rate_selection_needs_confirmed_packing_and_live_rates()
    {
        var (app, _, shipmentId) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        await using var _d = app;

        // Chưa xác nhận đóng gói
        await Assert.ThrowsAsync<BadRequestException>(() => Select(app, shipmentId, "rate_x"));

        await Run(app, p => p.ConfirmPackingShipmentAsync(shipmentId, default));
        // Chưa lấy rate (không có cache)
        await Assert.ThrowsAsync<BadRequestException>(() => Select(app, shipmentId, "rate_x"));

        var rateId = (await Run(app, p => p.GetRatesAsync(shipmentId, default))).AvailableRates!.Rates.First().RateId;
        app.Redis.Store.Clear();   // cache rate hết hạn
        await Assert.ThrowsAsync<BadRequestException>(() => Select(app, shipmentId, rateId));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.BuyLabelAsync(shipmentId, rateId, default)));
        Assert.Empty(app.Carrier.BuyRequests);
        Assert.Null((await ShipmentEntityAsync(app, shipmentId)).RateSelectedAt);
    }

    [Fact]
    public async Task Shipments_needing_a_new_label_are_listed_for_their_warehouse_only()
    {
        var (app, orderId, shipmentId) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        await using var _d = app;
        Assert.Empty(await Run(app, p => p.GetShipmentsNeedReplacementAsync(WarehouseId, default)));

        await using (var db = app.CreateDbContext())
        {
            var shipment = await db.Set<OrderWarehouseShipment>().SingleAsync(x => x.Id == shipmentId);
            shipment.LabelPurchaseStatus = LabelPurchaseStatus.NeedsReplacement;   // như sau void + từ chối hủy
            await db.SaveChangesAsync();
        }

        var row = Assert.Single(await Run(app, p => p.GetShipmentsNeedReplacementAsync(WarehouseId, default)));
        Assert.Equal(orderId, row.OrderId);
        Assert.Equal(shipmentId, row.ShipmentId);
        Assert.Equal(LabelPurchaseStatus.NeedsReplacement, row.LabelPurchaseStatus);
        Assert.False(string.IsNullOrWhiteSpace(row.WarehouseName));

        // Admin xem mọi kho; kho khác không có; khách không xem được
        app.ActAs(1, "Admin");
        Assert.Single(await Run(app, p => p.GetShipmentsNeedReplacementAsync(WarehouseId, default)));
        Assert.Empty(await Run(app, p => p.GetShipmentsNeedReplacementAsync(2, default)));
        app.ActAs(3, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => Run(app, p => p.GetShipmentsNeedReplacementAsync(WarehouseId, default)));
    }

    [Fact]
    public async Task Replacing_parcel_content_returns_dropped_items_to_unpacked_and_recalculates_the_spec()
    {
        var (app, orderId, shipmentId, parcel) = await PackingEditWorkflowTests.OneParcelAsync();
        await using var _d = app;
        Assert.True(parcel.Items.Count >= 2, "đơn test cần ít nhất 2 variant");
        var kept = parcel.Items[0];
        var dropped = parcel.Items.Skip(1).ToList();

        // Đọc parcel / item
        Assert.Equal(parcel.TotalItemQuantity, (await Run(app, p => p.GetParcelAsync(shipmentId, parcel.ParcelId, default))).TotalItemQuantity);
        var items = await Run(app, p => p.GetParcelItemsAsync(shipmentId, parcel.ParcelId, default));
        Assert.Equal(parcel.Items.Select(x => (x.ProductVariantId, x.Quantity)).OrderBy(x => x),
                     items.Select(x => (x.ProductVariantId, x.Quantity)).OrderBy(x => x));
        await Assert.ThrowsAsync<NotFoundException>(() => Run(app, p => p.GetParcelAsync(shipmentId, 999999, default)));
        await Assert.ThrowsAsync<NotFoundException>(() => Run(app, p => p.GetParcelItemsAsync(shipmentId, 999999, default)));

        // Chỉ giữ variant đầu → các variant còn lại về "chưa đóng gói"; spec tính lại
        var updated = await Run(app, p => p.UpdateParcelAsync(shipmentId, parcel.ParcelId,
            new UpdateParcelRequest { UpdateParcelItem = [new() { ProductVariantId = kept.ProductVariantId, Quantity = kept.Quantity }] }, default));
        var line = Assert.Single(updated.Items);
        Assert.Equal((kept.ProductVariantId, kept.Quantity), (line.ProductVariantId, line.Quantity));
        Assert.True(updated.FinalSpec.TotalWeight < parcel.FinalSpec.TotalWeight);

        var detail = await Run(app, p => p.GetPackingDetailAsync(orderId, WarehouseId, default));
        Assert.Equal(dropped.Select(x => (x.ProductVariantId, x.Quantity)).OrderBy(x => x),
                     detail.RemainingItems.Select(x => (x.ProductVariantId, x.Quantity)).OrderBy(x => x));

        // Shipment mới chưa có parcel → không xác nhận đóng gói được
        var empty = await Run(app, p => p.CreateShipmentAsync(orderId, WarehouseId, default));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.ConfirmPackingShipmentAsync(empty.ShipmentId, default)));
    }

    [Fact]
    public async Task Shipment_update_sets_method_and_carrier_but_never_label_fields_or_overrides()
    {
        var (app, _, shipmentId) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        await using var _d = app;

        var dto = await Run(app, p => p.UpdateShipmentAsync(shipmentId,
            new UpdateShipmentRequest { FulfillmentShippingMethod = "Giao tiêu chuẩn", ShippingProvider = "TestCarrier" }, default));
        Assert.Equal("Giao tiêu chuẩn", dto.FulfillmentShippingMethod);
        var entity = await ShipmentEntityAsync(app, shipmentId);
        Assert.Equal("Giao tiêu chuẩn", entity.FulfillmentShippingMethodName);
        Assert.Equal("TestCarrier", entity.Carrier);

        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.UpdateShipmentAsync(shipmentId, null!, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.UpdateShipmentAsync(shipmentId,
            new UpdateShipmentRequest { FulfillmentShippingRate = 1 }, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.UpdateShipmentAsync(shipmentId,
            new UpdateShipmentRequest { IsShippingPreferenceOverridden = true, ShippingOverrideReason = "khách yêu cầu" }, default)));
    }
}
