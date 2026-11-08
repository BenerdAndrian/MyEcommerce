using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Nhánh lỗi của hàng đổi chưa có test (đo độ phủ AfterSaleLogisticsService 2026-11-08): vật tư add-on của món thay thế,
// khoản thu gộp chưa báo được lúc kiểm định, báo phí lại khi kế hoạch kho đổi, hãng từ chối hủy nhãn.
// Chung một nguyên tắc: chưa đủ điều kiện → không giữ tồn, không mua nhãn, số tiền khách trả khớp với dòng phí.
public class ExchangeReplacementFailurePathTests
{
    private const int AdminId = 1;
    private const int MaterialVariantId = 4;
    private static readonly decimal LabelCost = 5m * TestFixtures.TestUsdToVndRate;

    private static IAfterSaleLogisticsService Logistics(IServiceProvider sp) => sp.GetRequiredService<IAfterSaleLogisticsService>();

    private static async Task SetStockAsync(AppHarness app, int variantId, int warehouseId, int available)
    {
        await using var db = app.CreateDbContext();
        var stock = await db.Set<es.Stock>().SingleOrDefaultAsync(x => x.ProductVariantID == variantId && x.WarehouseID == warehouseId);
        if (stock == null)
            db.Set<es.Stock>().Add(new es.Stock { ProductVariantID = variantId, WarehouseID = warehouseId, OnHand = available, ReservedQuantity = 0 });
        else
            stock.OnHand = stock.ReservedQuantity + available;
        await db.SaveChangesAsync();
    }

    private static async Task<int> ShipmentCountAsync(AppHarness app, int afterSaleId, AfterSaleShipmentPurpose purpose)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<OrderWarehouseShipment>().CountAsync(x => x.AftersaleId == afterSaleId && x.AfterSalePurpose == purpose);
    }

    // Shop chịu phí (đổi ý, cài đặt Shop): hàng trả về kho + kiểm định đạt, không có khoản thu nào
    private static async Task<(AppHarness App, int AfterSaleId)> InspectedShopPaidExchangeAsync()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await ExchangeShippingTests.SetPayerAsync(app, ExchangeShippingPayer.Shop);
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);
        return (app, afterSaleId);
    }

    private static async Task InspectPassAsync(AppHarness app, int afterSaleId)
    {
        await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(app, afterSaleId);
        await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveInspection(afterSaleId, "đạt"));
    }

    // Món thay thế có add-on dùng vật tư (hộp quà…): thiếu vật tư ở kho gửi → 400, không giữ tồn món thay thế;
    // đủ → vật tư được giữ ở CÙNG kho với phần hàng đầu tiên và nằm trong kiện đầu (bán khi kiện rời kho)
    [Fact]
    public async Task Replacement_add_on_material_must_be_in_stock_at_the_shipping_warehouse_and_is_reserved_with_it()
    {
        var (app, afterSaleId) = await InspectedShopPaidExchangeAsync();
        await using var _ = app;
        await using (var db = app.CreateDbContext())
        {
            var exchangeItem = await db.Set<AfterSalesExchangeItem>().SingleAsync(x => x.AfterSalesId == afterSaleId);
            db.Set<AfterSaleExchangeAddOn>().Add(new AfterSaleExchangeAddOn
            {
                ExchangeItemId = exchangeItem.Id, AddOnId = 1, Name = "Hộp quà", ChargeQuantity = 1,
                MaterialVariantId = MaterialVariantId, MaterialQuantity = 1
            });
            await db.SaveChangesAsync();
        }
        await InspectPassAsync(app, afterSaleId);

        await SetStockAsync(app, MaterialVariantId, 2, 0);
        var replacementBefore = await AfterSaleLogisticsWorkflowTests.StockAsync(app, 3, 2);
        await app.ActAsAdminOperatorAsync(AdminId);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default)));
        Assert.Equal(replacementBefore, await AfterSaleLogisticsWorkflowTests.StockAsync(app, 3, 2));
        Assert.Equal(0, await ShipmentCountAsync(app, afterSaleId, AfterSaleShipmentPurpose.Replacement));

        await SetStockAsync(app, MaterialVariantId, 2, 5);
        var materialBefore = await AfterSaleLogisticsWorkflowTests.StockAsync(app, MaterialVariantId, 2);
        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        var replacement = Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        Assert.Equal(2, replacement.WarehouseId);
        Assert.Equal(materialBefore.Reserved + 1, (await AfterSaleLogisticsWorkflowTests.StockAsync(app, MaterialVariantId, 2)).Reserved);
        Assert.Equal(replacementBefore.Reserved + 1, (await AfterSaleLogisticsWorkflowTests.StockAsync(app, 3, 2)).Reserved);

        await using (var db = app.CreateDbContext())
        {
            var items = await db.Set<Parcel>().AsNoTracking()
                .Where(x => x.OrderWarehouseShipmentId == replacement.ShipmentId)
                .SelectMany(x => x.ParcelItems)
                .ToListAsync();
            Assert.Contains(items, x => x.ProductVariantId == 3 && x.Quantity == 1);
            Assert.Contains(items, x => x.ProductVariantId == MaterialVariantId && x.Quantity == 1);
        }

        // Gọi lại: idempotent, không giữ tồn lần 2
        await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        Assert.Equal(materialBefore.Reserved + 1, (await AfterSaleLogisticsWorkflowTests.StockAsync(app, MaterialVariantId, 2)).Reserved);
    }

    // Khách chịu phí gửi hàng đổi nhưng hãng lỗi lúc kiểm định: kiểm định vẫn đạt, chưa có khoản gộp; kho tạo hàng đổi →
    // báo phí lúc đó + 409 (không giữ tồn); gọi lại khi chưa trả → 400; trả xong → tạo được
    [Fact]
    public async Task Combined_charge_missed_at_inspection_is_quoted_when_the_warehouse_creates_the_replacement()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);

        await app.ActAsAdminOperatorAsync(AdminId);
        var returnShipment = Assert.Single((await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default))).Shipments);
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment));
        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment);
        Assert.True(await AfterSaleLogisticsWorkflowTests.TrackAsync(app, tracking, ShipmentStatus.Delivered));
        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(afterSaleId, null, default));

        app.Carrier.FailRatesWith = new HttpRequestException("carrier down");
        await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveInspection(afterSaleId, "đạt"));
        app.Carrier.FailRatesWith = null;
        var inspected = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        Assert.Equal(InspectionStatus.Approved, inspected.InspectionStatus);
        Assert.DoesNotContain(inspected.Payments, x => x.Purpose == PaymentPurpose.AfterSaleExchangeCharge);

        var stockBefore = await AfterSaleLogisticsWorkflowTests.StockAsync(app, 3, 2);
        Assert.Contains("thanh toán", (await Assert.ThrowsAsync<ConflictException>(() =>
            app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default)))).Message);
        var view = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        var charge = Assert.Single(view.Payments, x => x.Purpose == PaymentPurpose.AfterSaleExchangeCharge);
        Assert.Equal((PaymentStatus.Pending, LabelCost), (charge.Status, charge.Amount));
        Assert.Equal(stockBefore, await AfterSaleLogisticsWorkflowTests.StockAsync(app, 3, 2));

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default)));
        Assert.Equal(0, await ShipmentCountAsync(app, afterSaleId, AfterSaleShipmentPurpose.Replacement));

        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        Assert.Equal(stockBefore.Reserved + 1, (await AfterSaleLogisticsWorkflowTests.StockAsync(app, 3, 2)).Reserved);
    }

    // Báo phí quá hạn + kho đã báo hết hàng: báo lại theo kế hoạch mới (dòng kho cũ bỏ, dòng kho mới thêm), khoản gộp = tổng dòng mới
    [Fact]
    public async Task Stale_quote_follows_the_new_warehouse_plan_and_the_payment_matches_the_new_lines()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);
        await ExchangeShippingTests.PrepayAndShipReturnAsync(app, afterSaleId);
        var line = Assert.Single((await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default))).ChargeLines);
        Assert.Equal(2, line.WarehouseId);

        await using (var db = app.CreateDbContext())
        {
            var stored = await db.Set<AfterSaleChargeLine>().SingleAsync(x => x.Id == line.Id);
            stored.QuotedAt = DateTime.UtcNow.AddHours(-25);
            await db.SaveChangesAsync();
        }
        await SetStockAsync(app, 3, 2, 0);
        await SetStockAsync(app, 3, 1, 3);
        app.Carrier.RateTemplates = [("TestGround", "TestCarrier", 6.00m, 5)];

        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        var view = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        var fresh = Assert.Single(view.ChargeLines);
        Assert.Equal((1, 6m * TestFixtures.TestUsdToVndRate), (fresh.WarehouseId!.Value, fresh.Amount));
        var charge = Assert.Single(view.Payments, x => x.Purpose == PaymentPurpose.AfterSaleExchangeCharge);
        Assert.Equal((PaymentStatus.Paid, fresh.Amount, fresh.PaymentId), (charge.Status, charge.Amount, charge.PaymentId));
        Assert.Equal(fresh.Amount, view.ExchangeChargeAmount);

        // Hàng đổi gửi từ đúng kho đã báo phí; duyệt chênh lệch với mức 0 → 400
        await app.ActAsAdminOperatorAsync(AdminId);
        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        var replacement = Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        Assert.Equal(1, replacement.WarehouseId);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).ApproveShippingVarianceAsync(afterSaleId,
            replacement.ShipmentId, new ApproveShippingVarianceDto { MaxLabelCost = 0m, Reason = "thử" }, default)));
    }

    // Hai request tạo hàng đổi cùng lúc (request kia commit ngay trước khi request này mở transaction): chỉ một vận đơn,
    // giữ tồn đúng một lần — cả khi kho gửi đã có trong đơn lẫn khi kho gửi chưa từng giao đơn này
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Concurrent_replacement_creation_makes_one_shipment_and_reserves_once(int shippingWarehouseId)
    {
        var (app, afterSaleId) = await InspectedShopPaidExchangeAsync();
        await using var _ = app;
        await InspectPassAsync(app, afterSaleId);
        await SetStockAsync(app, 3, 1, shippingWarehouseId == 1 ? 3 : 0);
        await SetStockAsync(app, 3, 2, shippingWarehouseId == 2 ? 3 : 0);
        var before = await AfterSaleLogisticsWorkflowTests.StockAsync(app, 3, shippingWarehouseId);

        await app.ActAsAdminOperatorAsync(AdminId);
        app.TransactionHook.BeforeNextTransaction = () =>
            app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));

        var replacement = Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        Assert.Equal(shippingWarehouseId, replacement.WarehouseId);
        Assert.Equal(1, await ShipmentCountAsync(app, afterSaleId, AfterSaleShipmentPurpose.Replacement));
        Assert.Equal(before.Reserved + 1, (await AfterSaleLogisticsWorkflowTests.StockAsync(app, 3, shippingWarehouseId)).Reserved);
    }

    // Hai request tạo vận đơn trả cùng lúc (request kia commit ngay trước khi request này ghi): chỉ một vận đơn trả
    // → không thể mua hai nhãn cho một lần trả hàng
    [Fact]
    public async Task Concurrent_return_shipment_preparation_makes_one_shipment()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var returnId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        await MakeWarehouse2NearestToPickupAsync(app, returnId);

        await app.ActAsAdminOperatorAsync(AdminId);
        app.TransactionHook.BeforeNextTransaction = () =>
            app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(returnId, default));
        var prepared = await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(returnId, default));

        Assert.Equal(2, Assert.Single(prepared.Shipments).WarehouseId);   // kho chưa từng giao đơn này
        Assert.Equal(1, await ShipmentCountAsync(app, returnId, AfterSaleShipmentPurpose.Return));
        await using var db = app.CreateDbContext();
        var warehouses = await db.Set<OrderWarehouse>().AsNoTracking().Where(x => x.OrderId == orderId)
            .GroupBy(x => x.WarehouseId).Select(g => g.Count()).ToListAsync();
        Assert.All(warehouses, count => Assert.Equal(1, count));
    }

    // Kho 2 (chưa giao đơn này) ngay tại địa chỉ lấy hàng, kho 1 ở xa → hàng trả về kho 2
    private static async Task MakeWarehouse2NearestToPickupAsync(AppHarness app, int afterSaleId)
    {
        const double lat = 10.77, lng = 106.70;
        await using var db = app.CreateDbContext();
        var afterSale = await db.Set<AfterSales>().Include(x => x.AfterSalePickUpAddressSnapshot).SingleAsync(x => x.Id == afterSaleId);
        (afterSale.AfterSalePickUpAddressSnapshot.Latitude, afterSale.AfterSalePickUpAddressSnapshot.Longitude) = (lat, lng);
        foreach (var warehouse in await db.Set<Warehouse>().Where(x => x.Id == 1 || x.Id == 2).ToListAsync())
            (warehouse.Latitude, warehouse.Longitude) = warehouse.Id == 2 ? (lat, lng) : (21.03, 105.85);
        await db.SaveChangesAsync();
    }

    // Tự gửi: kho đã nhận hàng thì khách không khai / sửa mã vận đơn được nữa (409), dữ liệu đã khai giữ nguyên
    [Fact]
    public async Task Self_ship_details_are_locked_once_the_warehouse_received_the_return()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var returnId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        await using (var db = app.CreateDbContext())
        {
            var stored = await db.Set<AfterSales>().SingleAsync(x => x.Id == returnId);
            (stored.ReturnMethod, stored.SelfShipCarrier, stored.SelfShipTrackingCode, stored.ReturnReceivedAt) =
                (ReturnMethod.SelfShip, "Viettel Post", "VTP1", DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        app.ActAs(3, "Customer");
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Logistics(sp).SubmitSelfShipAsync(returnId,
            new SelfShipSubmitDto { Carrier = "J&T", TrackingCode = "JT2" }, default)));
        await using (var db = app.CreateDbContext())
        {
            var stored = await db.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == returnId);
            Assert.Equal(("Viettel Post", "VTP1"), (stored.SelfShipCarrier, stored.SelfShipTrackingCode));
        }
    }

    // Hãng từ chối hủy nhãn: 400 với lý do, nhãn + kiện giữ nguyên trạng thái đã mua (không "hủy giả" trong hệ thống)
    [Fact]
    public async Task Carrier_refusing_to_void_keeps_the_label_purchased()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var returnId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        await app.ActAsAdminOperatorAsync(AdminId);
        var shipment = Assert.Single((await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(returnId, default))).Shipments);
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, shipment);

        app.Carrier.RefuseVoid = true;
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).VoidShipmentLabelAsync(returnId, shipment.ShipmentId, default)));
        Assert.Single(app.Carrier.VoidRequests);

        await using (var db = app.CreateDbContext())
        {
            var stored = await db.Set<OrderWarehouseShipment>().AsNoTracking().Include(x => x.Parcels).SingleAsync(x => x.Id == shipment.ShipmentId);
            Assert.Equal((LabelPurchaseStatus.Purchased, tracking), (stored.LabelPurchaseStatus, stored.TrackingCode));
            Assert.All(stored.Parcels, x => Assert.Equal(ParcelStatus.LabelPurchased, x.Status));
        }

        // Hãng đồng ý ở lần sau → hủy được
        app.Carrier.RefuseVoid = false;
        await app.RunAsync(sp => Logistics(sp).VoidShipmentLabelAsync(returnId, shipment.ShipmentId, default));
        await using (var db = app.CreateDbContext())
            Assert.Equal(LabelPurchaseStatus.Voided,
                (await db.Set<OrderWarehouseShipment>().AsNoTracking().SingleAsync(x => x.Id == shipment.ShipmentId)).LabelPurchaseStatus);
    }
}
