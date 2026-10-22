using System.Net;
using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// P0: mua label không được mua trùng và không được mất label đã trả tiền.
// Carrier giả: label "bán" được ghi vào Sold; LookupPurchasedLabelsAsync đọc lại từ đó (đối soát).
public class LabelPurchaseIdempotencyTests
{
    private const int WarehouseId = 1;

    internal sealed record Ready(AppHarness App, int OrderId, int ShipmentId, string RateId);

    internal sealed record Packing0(AppHarness App, int OrderId, int ShipmentId);

    // Đơn VNPay đã thanh toán (IPN test), admin xác nhận, đóng gói xong, đã lấy rates
    internal static async Task<Ready> ReadyForLabelAsync()
    {
        var (app, orderId, shipmentId) = await ReadyForPackingAsync();
        await app.RunAsync(sp => Packing(sp).ConfirmPackingShipmentAsync(shipmentId, default));
        var rates = await app.RunAsync(sp => Packing(sp).GetRatesAsync(shipmentId, default));

        return new Ready(app, orderId, shipmentId, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId);
    }

    // Đơn VNPay đã thanh toán (IPN test), admin xác nhận; shipment đầu tiên đang đóng gói (chưa xác nhận)
    internal static async Task<Packing0> ReadyForPackingAsync()
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(3, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));

        // Thanh toán qua IPN thật (ký bằng secret test của harness)
        var query = new Uri(placed.PaymentUrl!).Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
        var ipn = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = query["vnp_TmnCode"],
            ["vnp_TxnRef"] = query["vnp_TxnRef"],
            ["vnp_Amount"] = query["vnp_Amount"],
            ["vnp_ResponseCode"] = "00",
            ["vnp_TransactionStatus"] = "00",
            ["vnp_TransactionNo"] = "90001"
        };
        var signed = ipn.Append(new(VnPaySignature.SecureHashKey,
            VnPaySignature.Sign(VnPaySignature.BuildQuery(ipn), AppHarness.VnPayTestSecret))).ToList();
        Assert.Equal("00", (await app.RunAsync(sp => sp.GetRequiredService<IVnPayService>().HandleIpnAsync(signed))).RspCode);

        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ConfirmOrderAsync(placed.OrderId));
        var shipmentId = (await app.RunAsync(sp => Packing(sp).GetShipmentsAsync(placed.OrderId, WarehouseId, default))).Single().ShipmentId;

        return new Packing0(app, placed.OrderId, shipmentId);
    }

    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();

    private static Task<ShipmentManagementModelData> Buy(Ready r) =>
        r.App.RunAsync(sp => Packing(sp).BuyLabelAsync(r.ShipmentId, r.RateId, default));

    private static Task<ShipmentManagementModelData> Reconcile(Ready r) =>
        r.App.RunAsync(sp => Packing(sp).ReconcileLabelPurchaseAsync(r.ShipmentId, default));

    private static async Task<OrderWarehouseShipment> ShipmentAsync(Ready r)
    {
        await using var db = r.App.CreateDbContext();
        return await db.Set<OrderWarehouseShipment>().AsNoTracking().SingleAsync(x => x.Id == r.ShipmentId);
    }

    // Claim cũ hơn ngưỡng đối soát (thay vì chờ 5 phút)
    private static async Task AgeClaimAsync(Ready r)
    {
        await using var db = r.App.CreateDbContext();
        var shipment = await db.Set<OrderWarehouseShipment>().SingleAsync(x => x.Id == r.ShipmentId);
        shipment.UpdatedAt = DateTime.UtcNow.AddMinutes(-10);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_second_request_while_the_first_is_buying_is_rejected_without_calling_the_carrier()
    {
        var r = await ReadyForLabelAsync();
        await using var _ = r.App;

        Exception? second = null;
        r.App.Carrier.DuringBuy = async () =>
        {
            r.App.Carrier.DuringBuy = null;
            second = await Record.ExceptionAsync(() => Buy(r));
        };

        await Buy(r);

        Assert.IsType<ConflictException>(second);
        Assert.Single(r.App.Carrier.BuyRequests);
        Assert.Equal(LabelPurchaseStatus.Purchased, (await ShipmentAsync(r)).LabelPurchaseStatus);
    }

    [Fact]
    public async Task Database_failure_after_the_carrier_sold_the_label_is_recovered_by_reconciliation_without_buying_again()
    {
        var r = await ReadyForLabelAsync();
        await using var _ = r.App;
        r.App.Carrier.DuringBuy = () =>
        {
            r.App.Carrier.DuringBuy = null;
            r.App.SaveFailure.FailNextSave = true;
            return Task.CompletedTask;
        };

        await Assert.ThrowsAsync<ConflictException>(() => Buy(r));

        // Ý định đã lưu trước khi gọi carrier; label đã bán nhưng DB chưa ghi nhận
        var stuck = await ShipmentAsync(r);
        Assert.Equal(LabelPurchaseStatus.PurchaseInProgress, stuck.LabelPurchaseStatus);
        await using (var db = r.App.CreateDbContext())
        {
            var intent = await db.Set<OrderWarehouseShipmentParcelProvider>().AsNoTracking().SingleAsync();
            Assert.True(r.App.Carrier.Sold.ContainsKey(intent.ExternalShipmentId));
            Assert.Null(intent.TrackingNumber);
        }

        // Không mua lại, không đối soát khi claim còn mới
        await Assert.ThrowsAsync<ConflictException>(() => Buy(r));
        await Assert.ThrowsAsync<ConflictException>(() => Reconcile(r));
        Assert.Single(r.App.Carrier.BuyRequests);

        await AgeClaimAsync(r);
        await Reconcile(r);

        var shipment = await ShipmentAsync(r);
        Assert.Equal(LabelPurchaseStatus.Purchased, shipment.LabelPurchaseStatus);
        Assert.StartsWith("TESTTRACK", shipment.TrackingCode);
        Assert.Equal(5.00m, shipment.ActualShippingRate);
        Assert.Single(r.App.Carrier.BuyRequests);
        Assert.Single(r.App.Carrier.LookupRequests);

        await using (var db = r.App.CreateDbContext())
        {
            Assert.Equal(OrderFulfillmentStatus.LabelPurchased,
                (await db.Orders.AsNoTracking().SingleAsync(x => x.Id == r.OrderId)).OrderFulfillmentStatus);
            Assert.Equal(ParcelStatus.LabelPurchased, (await db.Set<Parcel>().AsNoTracking().SingleAsync()).Status);
        }
    }

    [Fact]
    public async Task A_definite_carrier_refusal_releases_the_claim_so_the_label_can_be_bought_later()
    {
        var r = await ReadyForLabelAsync();
        await using var _ = r.App;
        r.App.Carrier.FailBuyWith = new HttpRequestException("rate expired", null, HttpStatusCode.UnprocessableEntity);

        await Assert.ThrowsAsync<BadRequestException>(() => Buy(r));
        Assert.Equal(LabelPurchaseStatus.Failed, (await ShipmentAsync(r)).LabelPurchaseStatus);
        Assert.Empty(r.App.Carrier.Sold);

        r.App.Carrier.FailBuyWith = null;
        var rates = await r.App.RunAsync(sp => Packing(sp).GetRatesAsync(r.ShipmentId, default));
        await r.App.RunAsync(sp => Packing(sp).BuyLabelAsync(r.ShipmentId, rates.AvailableRates!.Rates.First().RateId, default));

        Assert.Equal(LabelPurchaseStatus.Purchased, (await ShipmentAsync(r)).LabelPurchaseStatus);
        Assert.Single(r.App.Carrier.Sold);
    }

    [Fact]
    public async Task An_ambiguous_failure_blocks_rebuying_and_reconciliation_finds_the_label_the_carrier_sold()
    {
        var r = await ReadyForLabelAsync();
        await using var _ = r.App;
        r.App.Carrier.FailBuyWith = new TaskCanceledException("timeout");
        r.App.Carrier.FailAfterSelling = true;

        await Assert.ThrowsAsync<ConflictException>(() => Buy(r));
        Assert.Equal(LabelPurchaseStatus.PurchaseInProgress, (await ShipmentAsync(r)).LabelPurchaseStatus);

        r.App.Carrier.FailBuyWith = null;
        await Assert.ThrowsAsync<ConflictException>(() => Buy(r));
        Assert.Single(r.App.Carrier.BuyRequests);

        await AgeClaimAsync(r);
        await Reconcile(r);

        Assert.Equal(LabelPurchaseStatus.Purchased, (await ShipmentAsync(r)).LabelPurchaseStatus);
        Assert.Single(r.App.Carrier.Sold);
    }

    [Fact]
    public async Task Reconciliation_releases_the_claim_when_the_carrier_never_sold_a_label()
    {
        var r = await ReadyForLabelAsync();
        await using var _ = r.App;
        r.App.Carrier.FailBuyWith = new HttpRequestException("bad gateway", null, HttpStatusCode.BadGateway);

        await Assert.ThrowsAsync<ConflictException>(() => Buy(r));
        Assert.Equal(LabelPurchaseStatus.PurchaseInProgress, (await ShipmentAsync(r)).LabelPurchaseStatus);
        Assert.Empty(r.App.Carrier.Sold);

        await AgeClaimAsync(r);
        await Reconcile(r);
        Assert.Equal(LabelPurchaseStatus.NotPurchased, (await ShipmentAsync(r)).LabelPurchaseStatus);

        r.App.Carrier.FailBuyWith = null;
        await Buy(r);
        Assert.Equal(LabelPurchaseStatus.Purchased, (await ShipmentAsync(r)).LabelPurchaseStatus);
        Assert.Single(r.App.Carrier.Sold);
    }

    [Fact]
    public async Task Order_cannot_be_cancelled_while_a_label_purchase_is_unresolved()
    {
        var r = await ReadyForLabelAsync();
        await using var _ = r.App;
        r.App.Carrier.FailBuyWith = new HttpRequestException("bad gateway", null, HttpStatusCode.BadGateway);
        await Assert.ThrowsAsync<ConflictException>(() => Buy(r));

        // Khách yêu cầu hủy: label có thể đã mua → chờ admin, không hủy ngay (không trả tồn kho)
        r.App.ActAs(3, "Customer");
        await r.App.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>()
            .CancelOrderRequestAsync(r.OrderId, new CancelOrderRequestDto { Content = "test" }));
        var request = (await r.App.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>().GetMyCancelRequests())).Single();

        await using (var db = r.App.CreateDbContext())
            Assert.NotEqual(OrderFulfillmentStatus.Cancelled,
                (await db.Orders.AsNoTracking().SingleAsync(x => x.Id == r.OrderId)).OrderFulfillmentStatus);

        // Admin duyệt cũng bị chặn tới khi đối soát/void xong
        await r.App.ActAsAdminOperatorAsync(1);
        await Assert.ThrowsAsync<BadRequestException>(() => r.App.RunAsync(sp =>
            sp.GetRequiredService<ICancelRequestService>().ApproveCancelRequest(request.CancellationRequestId)));

        await using (var db = r.App.CreateDbContext())
        {
            Assert.NotEqual(OrderFulfillmentStatus.Cancelled,
                (await db.Orders.AsNoTracking().SingleAsync(x => x.Id == r.OrderId)).OrderFulfillmentStatus);
            Assert.Equal(5 + 2, (await db.Stocks.AsNoTracking().SingleAsync(x => x.ProductVariantID == 1 && x.WarehouseID == WarehouseId)).ReservedQuantity);
        }
    }

    [Fact]
    public async Task Rebuying_after_a_void_uses_a_new_provider_reference_and_gets_a_new_label()
    {
        var r = await ReadyForLabelAsync();
        await using var _ = r.App;
        r.App.Carrier.CreatesOrdersAtPurchase = true;
        var rates = await r.App.RunAsync(sp => Packing(sp).GetRatesAsync(r.ShipmentId, default));
        r = r with { RateId = rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId };

        await Buy(r);
        var first = (await ShipmentAsync(r)).TrackingCode;
        var firstReference = Assert.Single(Assert.Single(r.App.Carrier.BuyRequests).Parcels).ExternalShipmentId;

        // Khách xin hủy → admin void label ở provider → admin từ chối hủy → mua lại label
        r.App.ActAs(3, "Customer");
        await r.App.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>()
            .CancelOrderRequestAsync(r.OrderId, new CancelOrderRequestDto { Content = "test" }));
        await r.App.ActAsAdminOperatorAsync(1);
        var request = Assert.Single(await r.App.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>().GetAllCancelRequestAsync()));
        var voided = await r.App.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>()
            .VoidShippingPurchasesAsync(request.CancellationRequestId, default));
        Assert.True(voided.Success);
        Assert.Contains(firstReference, r.App.Carrier.Voided);
        Assert.Equal(LabelPurchaseStatus.Voided, (await ShipmentAsync(r)).LabelPurchaseStatus);
        await r.App.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>().RejectCancelRequest(request.CancellationRequestId, "Đơn đã bàn giao cho đơn vị vận chuyển"));
        Assert.Equal(LabelPurchaseStatus.NeedsReplacement, (await ShipmentAsync(r)).LabelPurchaseStatus);

        await Task.Delay(5);
        rates = await r.App.RunAsync(sp => Packing(sp).GetRatesAsync(r.ShipmentId, default));
        r = r with { RateId = rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId };
        await Buy(r);

        Assert.Equal(2, r.App.Carrier.BuyRequests.Count);
        var secondReference = Assert.Single(r.App.Carrier.BuyRequests[1].Parcels).ExternalShipmentId;
        Assert.NotEqual(firstReference, secondReference);
        var shipment = await ShipmentAsync(r);
        Assert.Equal(LabelPurchaseStatus.Purchased, shipment.LabelPurchaseStatus);
        Assert.NotEqual(first, shipment.TrackingCode);
    }
}
