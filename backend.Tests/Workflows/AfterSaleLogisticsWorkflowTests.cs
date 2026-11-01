using Ecommerce.Application.Interfaces.Services;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Logistics after-sale end to end (DI thật trên SQLite, carrier giả kiểu EasyPost, VNPay ký bằng secret test):
// vận đơn trả hàng (khách → kho) → label qua pipeline packing → tracking bàn giao → kho nhận → kiểm định →
// hoàn tiền / nhập lại tồn / chênh lệch đổi hàng (hoàn hoặc khách trả qua VNPay) → hàng đổi (giữ tồn, nhiều kho)
// → giao xong → Completed; kiểm định không đạt → khách trả phí ship → gửi trả. Trạng thái đơn gốc không đổi.
public class AfterSaleLogisticsWorkflowTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;
    private const int AdminId = 1;

    private static IAfterSalesService AfterSales(IServiceProvider sp) => sp.GetRequiredService<IAfterSalesService>();
    private static IAfterSaleLogisticsService Logistics(IServiceProvider sp) => sp.GetRequiredService<IAfterSaleLogisticsService>();
    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();

    internal static async Task<int> CreateReturnAsync(AppHarness app, int orderId, int quantity = 1, ReturnReason reason = ReturnReason.SpoiledProduct, bool approve = true)
    {
        int orderItemId;
        await using (var db = app.CreateDbContext())
            orderItemId = (await db.OrderItems.AsNoTracking().SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1)).Id;

        app.ActAs(CustomerId, "Customer");
        var request = await app.RunAsync(sp => AfterSales(sp).CreateReturnRequestAsync(new ReturnRequestModel
        {
            OrderId = orderId,
            OrderItemId = orderItemId,
            ProductVariantId = 1,
            Quantity = quantity,
            Reason = reason,
            PickUpAddressId = 1,
            ImageFiles = []
        }, default));

        if (!approve)
            return request.AfterSaleId;

        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => AfterSales(sp).ApproveAfterSalesRequestAsync(request.AfterSaleId, default));
        return request.AfterSaleId;
    }

    internal static async Task<int> CreateExchangeAsync(AppHarness app, int orderId, int toVariant, int quantity = 1, int toQuantity = 1,
        ExchangeReason reason = ExchangeReason.MindChange, List<AddOnSelectionInput>? toAddOns = null)
    {
        app.ActAs(CustomerId, "Customer");
        var request = await app.RunAsync(sp => AfterSales(sp).CreateExchangeRequestAsync(new ExchangeRequestModel
        {
            ProductExchangeFrom = new ProductExchangeFrom { OrderId = orderId, ProductVariantId = 1, Quantity = quantity },
            ProductExchangeTo = new ProductExchangeTo { ProductVariantId = toVariant, Quantity = toQuantity, AddOns = toAddOns ?? [] },
            Reason = reason,
            PickUpAddressId = 1,
            DeliveryAddressId = 2,
            ImageFiles = []
        }, default));

        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => AfterSales(sp).ApproveAfterSalesRequestAsync(request.AfterSaleId, default));
        return request.AfterSaleId;
    }

    // Lấy rate + mua label cho shipment after-sale qua đúng endpoint packing; trả mã tracking
    internal static async Task<string> BuyLabelAsync(AppHarness app, AfterSaleShipmentDto shipment)
    {
        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => Packing(sp).EnsureShipmentScopeAsync(shipment.OrderId, shipment.WarehouseId, shipment.ShipmentId, default));
        var rates = await app.RunAsync(sp => Packing(sp).GetRatesAsync(shipment.ShipmentId, default));
        await app.RunAsync(sp => Packing(sp).BuyLabelAsync(shipment.ShipmentId, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId, default));

        await using var db = app.CreateDbContext();
        return (await db.Set<OrderWarehouseShipment>().AsNoTracking().SingleAsync(x => x.Id == shipment.ShipmentId)).TrackingCode!;
    }

    internal static Task<bool> TrackAsync(AppHarness app, string trackingCode, ShipmentStatus status) =>
        app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = trackingCode, Status = status, OccurredAt = DateTime.UtcNow }, default));

    internal static async Task<(int OnHand, int Reserved)> StockAsync(AppHarness app, int variantId, int warehouseId)
    {
        await using var db = app.CreateDbContext();
        var stock = await db.Set<es.Stock>().AsNoTracking().SingleOrDefaultAsync(x => x.ProductVariantID == variantId && x.WarehouseID == warehouseId);
        return (stock?.OnHand ?? 0, stock?.ReservedQuantity ?? 0);
    }

    private static async Task<(OrderFulfillmentStatus Status, PaymentStatus Payment)> OrderStateAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId);
        return (order.OrderFulfillmentStatus, order.PaymentStatus);
    }

    private static async Task<Dictionary<int, OrderWarehouseStatus>> WarehouseStatesAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<OrderWarehouse>().AsNoTracking()
            .Where(x => x.OrderId == orderId)
            .ToDictionaryAsync(x => x.WarehouseId, x => x.Status);
    }

    private static async Task<int> SoldAsync(AppHarness app, int variantId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<ProductVariants>().AsNoTracking().Where(x => x.Id == variantId).Select(x => x.SoldQuantity).SingleAsync();
    }

    private static async Task<AfterSales> AfterSaleAsync(AppHarness app, int id)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == id);
    }

    // Khách trả qua VNPay: URL thật của ứng dụng → IPN thành công có chữ ký
    internal static async Task PayAfterSaleAsync(AppHarness app, int afterSaleId)
    {
        app.ActAs(CustomerId, "Customer");
        var url = await app.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(afterSaleId, "127.0.0.1"));
        var query = new Uri(url).Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
        var ipn = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = query["vnp_TmnCode"],
            ["vnp_TxnRef"] = query["vnp_TxnRef"],
            ["vnp_Amount"] = query["vnp_Amount"],
            ["vnp_ResponseCode"] = "00",
            ["vnp_TransactionStatus"] = "00",
            ["vnp_TransactionNo"] = "77001"
        };
        var signed = ipn.Append(new(VnPaySignature.SecureHashKey,
            VnPaySignature.Sign(VnPaySignature.BuildQuery(ipn), AppHarness.VnPayTestSecret))).ToList();
        Assert.Equal("00", (await app.RunAsync(sp => sp.GetRequiredService<IVnPayService>().HandleIpnAsync(signed))).RspCode);
        await app.ActAsAdminOperatorAsync(AdminId);
    }

    internal static async Task<AfterSaleShipmentDto> ShipReturnToWarehouseAsync(AppHarness app, int afterSaleId)
    {
        await app.ActAsAdminOperatorAsync(AdminId);
        var prepared = await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default));
        var returnShipment = Assert.Single(prepared.Shipments);
        Assert.Equal(AfterSaleShipmentPurpose.Return, returnShipment.Purpose);

        var tracking = await BuyLabelAsync(app, returnShipment);
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.InTransit));
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.Delivered));

        await app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(afterSaleId, "đã nhận", default));
        return returnShipment;
    }

    [Fact]
    public async Task Return_goes_customer_to_warehouse_through_the_label_pipeline_and_never_touches_the_order_state_or_stock()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var orderBefore = await OrderStateAsync(app, orderId);
        var warehousesBefore = await WarehouseStatesAsync(app, orderId);
        var stockBefore = await StockAsync(app, 1, 1);
        var afterSaleId = await CreateReturnAsync(app, orderId);

        // Chưa tạo vận đơn / chưa nhận hàng thì không kiểm định được
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(afterSaleId, null, default)));

        var prepared = await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default));
        var again = await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default));
        var shipment = Assert.Single(prepared.Shipments);
        Assert.Equal(shipment.ShipmentId, Assert.Single(again.Shipments).ShipmentId);
        Assert.Equal(1, shipment.WarehouseId);   // kho đã giao hàng gốc
        Assert.Equal(1, prepared.ReceivingWarehouseId);

        // Rate chiều ngược: từ địa chỉ pickup của khách tới kho
        var buysBefore = app.Carrier.BuyRequests.Count;
        var tracking = await BuyLabelAsync(app, shipment);
        var rateRequest = app.Carrier.RateRequests[^1];
        await using (var db = app.CreateDbContext())
        {
            var snapshot = (await db.Set<AfterSales>().AsNoTracking()
                .Include(x => x.AfterSalePickUpAddressSnapshot)
                .SingleAsync(x => x.Id == afterSaleId)).AfterSalePickUpAddressSnapshot;
            Assert.Equal(snapshot.ReceiverName, rateRequest.FromAddress.ContactName);
            Assert.Equal(snapshot.WardName, rateRequest.FromAddress.SecondUnitLocation);
            var warehouse = await db.Set<Warehouse>().AsNoTracking().SingleAsync(x => x.Id == 1);
            Assert.Equal(warehouse.WarehouseName, rateRequest.ToAddress.ContactName);
        }
        Assert.Equal(buysBefore + 1, app.Carrier.BuyRequests.Count);
        await using (var db = app.CreateDbContext())
        {
            // Không dùng lại tracking của chiều giao hàng gốc
            var outbound = await db.Set<OrderWarehouseShipment>().AsNoTracking()
                .SingleAsync(x => x.OrderWarehouse.OrderId == orderId && x.AftersaleId == null);
            Assert.NotEqual(outbound.TrackingCode, tracking);
        }

        // Mua lại label đã mua → từ chối, provider không bị gọi
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Packing(sp).BuyLabelAsync(shipment.ShipmentId, "x", default)));
        Assert.Equal(buysBefore + 1, app.Carrier.BuyRequests.Count);

        // Carrier lấy hàng: ghi nhận bàn giao, không bán tồn; giao tới kho: đơn gốc không đổi trạng thái
        Assert.Equal(warehousesBefore, await WarehouseStatesAsync(app, orderId));   // label trả hàng không đổi kho giao
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.InTransit));
        Assert.NotNull((await AfterSaleAsync(app, afterSaleId)).ReturnHandedOverAt);
        Assert.Equal(warehousesBefore, await WarehouseStatesAsync(app, orderId));
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.Delivered));
        Assert.Equal(stockBefore, await StockAsync(app, 1, 1));
        Assert.Equal(orderBefore, await OrderStateAsync(app, orderId));

        // Kho nhận hàng (idempotent) → kiểm định đạt → nghĩa vụ hoàn + Completed; hàng lỗi không nhập lại tồn
        var received = await app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(afterSaleId, "đủ hàng", default));
        var receivedAgain = await app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(afterSaleId, "lặp", default));
        Assert.Equal(received.ReturnReceivedAt, receivedAgain.ReturnReceivedAt);

        await app.RunAsync(sp => AfterSales(sp).ApproveInspection(afterSaleId, "đạt"));

        var done = await AfterSaleAsync(app, afterSaleId);
        Assert.Equal(AfterSaleRequestStatus.Completed, done.AfterSaleRequestStatus);
        Assert.Null(done.RestockedAt);
        Assert.Equal(stockBefore, await StockAsync(app, 1, 1));
        await using (var db = app.CreateDbContext())
            Assert.Single(await db.PaymentRefunds.AsNoTracking().Where(x => x.AfterSaleId == afterSaleId).ToListAsync());
        Assert.Equal(orderBefore.Status, (await OrderStateAsync(app, orderId)).Status);
    }

    [Fact]
    public async Task Cheaper_exchange_returns_to_the_warehouse_holding_the_replacement_restocks_refunds_the_gap_and_ships_from_there()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await ExchangeShippingTests.SetPayerAsync(app, ExchangeShippingPayer.Shop);   // test về tồn / chênh lệch, không về phí ship
        var orderBefore = await OrderStateAsync(app, orderId);

        // Variant 3 chỉ có tồn ở kho 2 (kho chưa từng giao đơn này)
        var afterSaleId = await CreateExchangeAsync(app, orderId, toVariant: 3);
        var returnShipment = await ShipReturnToWarehouseAsync(app, afterSaleId);
        Assert.Equal(2, returnShipment.WarehouseId);
        Assert.Equal(orderBefore, await OrderStateAsync(app, orderId));

        var warehousesAfterReturn = await WarehouseStatesAsync(app, orderId);
        Assert.Equal(OrderWarehouseStatus.Pending, warehousesAfterReturn[2]);   // kho chỉ có shipment after-sale
        var replacementStockBefore = await StockAsync(app, 3, 2);
        var (returnedSoldBefore, replacementSoldBefore) = (await SoldAsync(app, 1), await SoldAsync(app, 3));
        await app.RunAsync(sp => AfterSales(sp).ApproveInspection(afterSaleId, "đạt"));

        // Đổi ý → hàng trả nhập lại tồn bán được ở kho nhận (1 lần), không còn tính là đã bán
        var afterInspection = await AfterSaleAsync(app, afterSaleId);
        Assert.NotNull(afterInspection.RestockedAt);
        Assert.Equal((1, 0), await StockAsync(app, 1, 2));
        Assert.Equal(returnedSoldBefore - 1, await SoldAsync(app, 1));

        // Chênh lệch < 0 → nghĩa vụ hoàn đúng phần chênh lệch theo giá thực trả
        es.OrderItem line;
        await using (var db = app.CreateDbContext())
            line = await db.OrderItems.AsNoTracking().SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1);
        var paidForOne = OrderItemPricing.ShareForUnits(OrderItemPricing.PaidProductAmount(line), line.Quantity, 0, 1, "VND");
        Assert.Equal(17_990_000m - paidForOne, afterInspection.PriceGapAmount);
        Assert.True(afterInspection.IsPriceGapProcessed);
        await using (var db = app.CreateDbContext())
        {
            var gapRefund = await db.PaymentRefunds.AsNoTracking().SingleAsync(x => x.AfterSaleId == afterSaleId);
            Assert.Equal(PaymentRefundReason.AfterSaleExchangeGap, gapRefund.Reason);
            Assert.Equal(paidForOne - 17_990_000m, gapRefund.Amount);
        }

        // Hàng đổi: giữ tồn 1 lần ở kho 2, tạo lại không giữ thêm
        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        var replacement = Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        Assert.Equal(2, replacement.WarehouseId);
        Assert.Equal((replacementStockBefore.OnHand, replacementStockBefore.Reserved + 1), await StockAsync(app, 3, 2));

        // Rate tới địa chỉ giao hàng đổi; rời kho → bán tồn; giao xong → Completed, đơn gốc giữ nguyên
        var tracking = await BuyLabelAsync(app, replacement);
        await using (var db = app.CreateDbContext())
        {
            var delivery = (await db.Set<AfterSales>().AsNoTracking()
                .Include(x => x.AfterSaleDeliveryAddressSnapshot)
                .SingleAsync(x => x.Id == afterSaleId)).AfterSaleDeliveryAddressSnapshot!;
            Assert.Equal(delivery.WardName, app.Carrier.RateRequests[^1].ToAddress.SecondUnitLocation);
        }
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.InTransit));
        Assert.Equal((replacementStockBefore.OnHand - 1, replacementStockBefore.Reserved), await StockAsync(app, 3, 2));
        Assert.Equal(replacementSoldBefore + 1, await SoldAsync(app, 3));   // hàng đổi rời kho = bán
        Assert.Equal(AfterSaleRequestStatus.Approved, (await AfterSaleAsync(app, afterSaleId)).AfterSaleRequestStatus);
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.Delivered));
        Assert.Equal(AfterSaleRequestStatus.Completed, (await AfterSaleAsync(app, afterSaleId)).AfterSaleRequestStatus);
        Assert.Equal(orderBefore, await OrderStateAsync(app, orderId));
        Assert.Equal(warehousesAfterReturn, await WarehouseStatesAsync(app, orderId));

        // Item gốc không bị coi là "giao lại"; webhook lặp không bán tồn lần 2
        Assert.False(await TrackAsync(app, tracking, ShipmentStatus.Delivered));
        Assert.Equal((replacementStockBefore.OnHand - 1, replacementStockBefore.Reserved), await StockAsync(app, 3, 2));
        Assert.Equal(replacementSoldBefore + 1, await SoldAsync(app, 3));
    }

    [Fact]
    public async Task Pricier_exchange_waits_for_the_customer_to_pay_the_gap_through_vnpay_before_reserving_and_shipping()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var orderBefore = await OrderStateAsync(app, orderId);

        var afterSaleId = await CreateExchangeAsync(app, orderId, toVariant: 5, reason: ExchangeReason.SpoiledProduct);
        await ShipReturnToWarehouseAsync(app, afterSaleId);
        await app.RunAsync(sp => AfterSales(sp).ApproveInspection(afterSaleId, "đạt"));

        // Hàng lỗi: không nhập lại tồn; chênh lệch > 0 → khoản thu VNPay đang chờ
        var afterInspection = await AfterSaleAsync(app, afterSaleId);
        Assert.Null(afterInspection.RestockedAt);
        Assert.False(afterInspection.IsPriceGapProcessed);
        Assert.True(afterInspection.PriceGapAmount > 0);
        var view = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        var due = Assert.Single(view.Payments);
        Assert.Equal((PaymentPurpose.AfterSalePriceGap, PaymentStatus.Pending, afterInspection.PriceGapAmount!.Value), (due.Purpose, due.Status, due.Amount));

        var stockBefore = await StockAsync(app, 5, 1);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default)));
        Assert.Equal(stockBefore, await StockAsync(app, 5, 1));

        // Khách khác không lấy được link thanh toán; chủ yêu cầu trả qua VNPay → payment Paid, đơn gốc không đổi
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(afterSaleId, "127.0.0.1")));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default)));
        await PayAfterSaleAsync(app, afterSaleId);
        Assert.Equal(orderBefore, await OrderStateAsync(app, orderId));

        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        Assert.Equal(PaymentStatus.Paid, Assert.Single(created.Payments).Status);
        Assert.True(created.IsPriceGapProcessed);
        Assert.Equal((stockBefore.OnHand, stockBefore.Reserved + 1), await StockAsync(app, 5, 1));
    }

    [Fact]
    public async Task Replacement_stock_is_split_across_warehouses_when_one_cannot_cover_it()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await ExchangeShippingTests.SetPayerAsync(app, ExchangeShippingPayer.Shop);   // test về tồn / chênh lệch, không về phí ship
        await using (var db = app.CreateDbContext())
        {
            // Variant 3: kho 2 còn 1, kho 1 có 1 → 2 đơn vị phải lấy từ 2 kho
            var wh2 = await db.Set<es.Stock>().SingleAsync(x => x.ProductVariantID == 3 && x.WarehouseID == 2);
            wh2.OnHand = wh2.ReservedQuantity + 1;
            db.Set<es.Stock>().Add(new es.Stock { ProductVariantID = 3, WarehouseID = 1, OnHand = 1, ReservedQuantity = 0 });
            await db.SaveChangesAsync();
        }

        var afterSaleId = await CreateExchangeAsync(app, orderId, toVariant: 3, quantity: 2, toQuantity: 2);
        await ShipReturnToWarehouseAsync(app, afterSaleId);
        await app.RunAsync(sp => AfterSales(sp).ApproveInspection(afterSaleId, "đạt"));

        var wh2Before = await StockAsync(app, 3, 2);
        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        var replacements = created.Shipments.Where(x => x.Purpose == AfterSaleShipmentPurpose.Replacement).ToList();
        Assert.Equal([1, 2], replacements.Select(x => x.WarehouseId).OrderBy(x => x));
        Assert.Equal((1, 1), await StockAsync(app, 3, 1));
        Assert.Equal((wh2Before.OnHand, wh2Before.Reserved + 1), await StockAsync(app, 3, 2));

        // Chỉ hoàn tất khi mọi kiện hàng đổi đã giao
        var first = await BuyLabelAsync(app, replacements[0]);
        var second = await BuyLabelAsync(app, replacements[1]);
        Assert.True(await TrackAsync(app, first, ShipmentStatus.Delivered));
        Assert.Equal(AfterSaleRequestStatus.Approved, (await AfterSaleAsync(app, afterSaleId)).AfterSaleRequestStatus);
        Assert.True(await TrackAsync(app, second, ShipmentStatus.Delivered));
        Assert.Equal(AfterSaleRequestStatus.Completed, (await AfterSaleAsync(app, afterSaleId)).AfterSaleRequestStatus);
    }

    [Fact]
    public async Task Rejected_inspection_ships_back_only_after_the_customer_pays_both_ways_and_never_touches_stock()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await CreateReturnAsync(app, orderId);
        await ShipReturnToWarehouseAsync(app, afterSaleId);
        var stockBefore = await StockAsync(app, 1, 1);

        app.Carrier.RateRequests.Clear();
        await app.RunAsync(sp => AfterSales(sp).RejectInspection(afterSaleId, "trầy xước", InspectionReason.CustomerDamage));
        // Rule 33 (live 2026-11-02): khách thấy lý do không đạt (nhãn + ghi chú của kho), không phải ghi chú lúc nhận hàng
        app.ActAs(CustomerId, "Customer");
        var seen = await app.RunAsync(sp => AfterSales(sp).GetAfterSalesByIdAsync(afterSaleId, default));
        Assert.Equal(("Không đạt kiểm định: Hư hỏng do khách hàng. trầy xước", "trầy xước"), (seen.ResolutionNote, seen.InspectionNote));
        await app.ActAsAdminOperatorAsync(AdminId);
        // s13: báo giá gửi trả khai báo giá trị thực trả như label gửi trả (phí khách trả = phí carrier thu)
        var quotedValue = app.Carrier.RateRequests.Last().ParcelSpec.Sum(p => p.DeclaredValue ?? 0m);
        Assert.True(quotedValue > 0);

        // Phí = label chiều về đã mua (5 USD) + rate gửi trả rẻ nhất (5 USD), quy đổi VND, làm tròn
        var view = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        Assert.Equal(10m * TestFixtures.TestUsdToVndRate, view.SendBackShippingAmount);
        var due = Assert.Single(view.Payments);
        Assert.Equal((PaymentPurpose.AfterSaleShipping, PaymentStatus.Pending), (due.Purpose, due.Status));
        // Báo giá lại không tạo khoản thu thứ 2
        Assert.Single((await app.RunAsync(sp => Logistics(sp).QuoteSendBackAsync(afterSaleId, default))).Payments);

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).CreateSendBackShipmentAsync(afterSaleId, default)));
        await PayAfterSaleAsync(app, afterSaleId);

        var created = await app.RunAsync(sp => Logistics(sp).CreateSendBackShipmentAsync(afterSaleId, default));
        var sendBack = Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.SendBack);
        app.Carrier.RateRequests.Clear();
        var tracking = await BuyLabelAsync(app, sendBack);
        Assert.Equal(quotedValue, app.Carrier.RateRequests.Last().ParcelSpec.Sum(p => p.DeclaredValue ?? 0m));
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.InTransit));
        Assert.Equal(stockBefore, await StockAsync(app, 1, 1));   // hàng không đạt không phải tồn bán được
        Assert.True(await TrackAsync(app, tracking, ShipmentStatus.Delivered));

        var done = await AfterSaleAsync(app, afterSaleId);
        Assert.Equal(AfterSaleRequestStatus.Completed, done.AfterSaleRequestStatus);
        await using var db = app.CreateDbContext();
        Assert.Empty(await db.PaymentRefunds.AsNoTracking().Where(x => x.AfterSaleId == afterSaleId).ToListAsync());
    }

    [Fact]
    public async Task Voided_return_label_can_be_rebought_with_a_new_reference_and_duplicates_are_blocked_by_the_database()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        app.Carrier.CreatesOrdersAtPurchase = true;
        var afterSaleId = await CreateReturnAsync(app, orderId);

        var shipment = Assert.Single((await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default))).Shipments);
        await BuyLabelAsync(app, shipment);
        var firstReference = app.Carrier.BuyRequests[^1].Parcels.Single().ExternalShipmentId;

        var voided = await app.RunAsync(sp => Logistics(sp).VoidShipmentLabelAsync(afterSaleId, shipment.ShipmentId, default));
        Assert.Equal(LabelPurchaseStatus.Voided, voided.Shipments.Single().LabelPurchaseStatus);
        Assert.Contains(firstReference, app.Carrier.Voided);

        await Task.Delay(5);
        await BuyLabelAsync(app, shipment);
        Assert.NotEqual(firstReference, app.Carrier.BuyRequests[^1].Parcels.Single().ExternalShipmentId);

        // Unique index: thêm shipment trả hàng thứ 2 cho cùng after-sale/kho bị DB từ chối
        await using var db = app.CreateDbContext();
        var existing = await db.Set<OrderWarehouseShipment>().AsNoTracking().SingleAsync(x => x.Id == shipment.ShipmentId);
        db.Set<OrderWarehouseShipment>().Add(new OrderWarehouseShipment
        {
            OrderWarehouseId = existing.OrderWarehouseId,
            ShipmentNumber = 99,
            ShippingType = ShippingType.ReturnShipment,
            AftersaleId = afterSaleId,
            AfterSalePurpose = AfterSaleShipmentPurpose.Return,
            LabelPurchaseStatus = LabelPurchaseStatus.NotPurchased,
            CreatedAt = DateTime.UtcNow
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public void Logistics_endpoints_require_the_right_roles()
    {
        static string? Roles(string method) =>
            ((Microsoft.AspNetCore.Authorization.AuthorizeAttribute?)System.Attribute.GetCustomAttribute(
                typeof(InteractHub.Api.Controllers.AfterSalesController).GetMethod(method)!,
                typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute)))?.Roles;

        Assert.Equal("Admin,Warehouse", Roles(nameof(InteractHub.Api.Controllers.AfterSalesController.PrepareReturnShipment)));
        Assert.Equal("Admin,Warehouse", Roles(nameof(InteractHub.Api.Controllers.AfterSalesController.ReceiveReturn)));
        Assert.Equal("Admin,Warehouse", Roles(nameof(InteractHub.Api.Controllers.AfterSalesController.CreateReplacementShipments)));
        Assert.Equal("Admin,Warehouse", Roles(nameof(InteractHub.Api.Controllers.AfterSalesController.CreateSendBackShipment)));
        Assert.Equal("Admin", Roles(nameof(InteractHub.Api.Controllers.AfterSalesController.QuoteSendBack)));
        Assert.Equal("Admin", Roles(nameof(InteractHub.Api.Controllers.AfterSalesController.VoidShipmentLabel)));
        Assert.Equal("Customer", Roles(nameof(InteractHub.Api.Controllers.AfterSalesController.CreatePaymentUrl)));
    }

    // P5 2026-10-31: đổi hàng dùng chung quy tắc số lượng với trả hàng (ReturnableQuantity) — trước đây bỏ qua số đã hủy theo dòng
    [Fact]
    public async Task Exchange_cannot_exceed_the_quantity_left_after_line_cancellations()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await using (var db = app.CreateDbContext())
        {
            var item = await db.OrderItems.SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1);
            item.CancelledQuantity = item.Quantity;
            await db.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<BadRequestException>(() => CreateExchangeAsync(app, orderId, toVariant: 2));
        Assert.Contains("Chỉ còn 0", error.Message);
    }

    // s15p: hàng thay thế chỉ cho yêu cầu đổi đã đạt kiểm định và đủ tồn; thiếu tồn thì không tạo gì, không giữ tồn
    [Fact]
    public async Task Replacement_needs_an_inspected_exchange_and_enough_stock()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await ExchangeShippingTests.SetPayerAsync(app, ExchangeShippingPayer.Shop);   // test về tồn / chênh lệch, không về phí ship

        var returnId = await CreateReturnAsync(app, orderId);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(returnId, default)));

        var exchangeId = await CreateExchangeAsync(app, orderId, toVariant: 3);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(exchangeId, default)));

        await ShipReturnToWarehouseAsync(app, exchangeId);
        await app.RunAsync(sp => AfterSales(sp).ApproveInspection(exchangeId, "đạt"));
        await using (var db = app.CreateDbContext())
        {
            foreach (var stock in await db.Set<es.Stock>().Where(x => x.ProductVariantID == 3).ToListAsync())
                stock.OnHand = stock.ReservedQuantity;   // hết hàng bán được
            await db.SaveChangesAsync();
        }

        var message = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(exchangeId, default)));
        Assert.Contains("tồn kho", message.Message);
        Assert.DoesNotContain((await app.RunAsync(sp => Logistics(sp).GetAsync(exchangeId, default))).Shipments,
            x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
    }
}
