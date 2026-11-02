using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// P5: đường lỗi của khoản thu after-sale (mọi purpose): IPN lặp / giả / trễ, tiền về sau khi yêu cầu đã đóng hoặc khoản đã được miễn,
// báo lại phí đua với thanh toán, hoàn tiền khoản after-sale không đụng trạng thái đơn, mua nhãn trùng, đối soát tracking kiện after-sale.
public class AfterSalePaymentFailurePathTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;

    private static IAfterSaleLogisticsService Logistics(IServiceProvider sp) => sp.GetRequiredService<IAfterSaleLogisticsService>();
    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();

    private sealed record Due(AppHarness App, int OrderId, int AfterSaleId, int PaymentId, decimal Amount);

    // Đưa yêu cầu tới đúng lúc có khoản Pending của purpose cần thử (luồng thật, không ghi DB tay)
    private static async Task<Due> PendingAsync(PaymentPurpose purpose)
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        int afterSaleId;
        switch (purpose)
        {
            case PaymentPurpose.AfterSalePriceGap:
                await ExchangeShippingTests.SetPayerAsync(app, ExchangeShippingPayer.Shop);
                afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 5);
                await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(app, afterSaleId);
                await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveInspection(afterSaleId, "đạt"));
                break;
            case PaymentPurpose.AfterSaleShipping:
                afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
                await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(app, afterSaleId);
                await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().RejectInspection(afterSaleId, "trầy xước", InspectionReason.CustomerDamage));
                break;
            case PaymentPurpose.AfterSaleReturnShippingDifference:
                afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);
                var returnShipment = Assert.Single((await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default))).Shipments);
                await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment));
                break;
            case PaymentPurpose.AfterSaleReplacementShipping:
                await ExchangeShippingTests.SetSettingAsync(app, BusinessSettingKeys.AfterSalesExchangeShippingPricing, (int)ExchangeShippingPricing.ActualCost);
                afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);
                await ExchangeShippingTests.PrepayAndShipReturnAsync(app, afterSaleId);
                await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
                app.Carrier.RateTemplates = [("TestGround", "TestCarrier", 7.00m, 5)];
                var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
                await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app,
                    Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement)));
                break;
            case PaymentPurpose.AfterSaleExchangeCharge:
                afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);
                await ExchangeShippingTests.PrepayAndShipReturnAsync(app, afterSaleId);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(purpose));
        }

        await using var db = app.CreateDbContext();
        var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.AfterSaleId == afterSaleId && x.Purpose == purpose);
        Assert.Equal(PaymentStatus.Pending, payment.PaymentStatus);
        return new Due(app, orderId, afterSaleId, payment.Id, payment.Amount);
    }

    private static async Task<int> OpenLinkAsync(Due due)
    {
        due.App.ActAs(CustomerId, "Customer");
        var url = await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(due.AfterSaleId, "127.0.0.1"));
        await due.App.ActAsAdminOperatorAsync(AdminId);
        var query = new Uri(url).Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
        return int.Parse(query["vnp_TxnRef"]);
    }

    private static List<KeyValuePair<string, string>> Ipn(int txnRef, decimal amount, string code = "00", string no = "88001", string secret = AppHarness.VnPayTestSecret)
    {
        var ipn = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = "HARNESS1",
            ["vnp_TxnRef"] = txnRef.ToString(),
            ["vnp_Amount"] = ((long)(amount * 100)).ToString(),
            ["vnp_ResponseCode"] = code,
            ["vnp_TransactionStatus"] = code,
            ["vnp_TransactionNo"] = no
        };
        return ipn.Append(new(VnPaySignature.SecureHashKey, VnPaySignature.Sign(VnPaySignature.BuildQuery(ipn), secret))).ToList();
    }

    private static async Task<string> SendIpnAsync(AppHarness app, List<KeyValuePair<string, string>> ipn) =>
        (await app.RunAsync(sp => sp.GetRequiredService<IVnPayService>().HandleIpnAsync(ipn))).RspCode;

    private static async Task<es.Payment> PaymentAsync(Due due)
    {
        await using var db = due.App.CreateDbContext();
        return await db.Payments.AsNoTracking().SingleAsync(x => x.Id == due.PaymentId);
    }

    private static async Task<List<PaymentRefund>> RefundsAsync(Due due)
    {
        await using var db = due.App.CreateDbContext();
        return await db.PaymentRefunds.AsNoTracking().Where(x => x.PaymentId == due.PaymentId).ToListAsync();
    }

    private static async Task<(PaymentStatus Order, PaymentStatus OrderPayment, DateTime? PaidAt)> OrderMoneyAsync(Due due)
    {
        await using var db = due.App.CreateDbContext();
        var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == due.OrderId);
        var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == due.OrderId && x.AfterSaleId == null);
        return (order.PaymentStatus, payment.PaymentStatus, payment.PaidAt);
    }

    private static async Task CloseNotReturnedAsync(Due due)
    {
        await using (var db = due.App.CreateDbContext())
        {
            (await db.Set<AfterSales>().SingleAsync(x => x.Id == due.AfterSaleId)).ReturnHandoverDeadline = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        }
        await due.App.ActAsAdminOperatorAsync(AdminId);
        await due.App.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().CloseNotReturnedAsync(due.AfterSaleId, "Khách không gửi", default));
    }

    public static TheoryData<PaymentPurpose> Purposes => new()
    {
        PaymentPurpose.AfterSalePriceGap,
        PaymentPurpose.AfterSaleShipping,
        PaymentPurpose.AfterSaleReturnShippingDifference,
        PaymentPurpose.AfterSaleReplacementShipping,
        PaymentPurpose.AfterSaleExchangeCharge
    };

    [Theory]
    [MemberData(nameof(Purposes))]
    public async Task Forged_wrong_and_replayed_ipns_pay_once_and_never_touch_the_order(PaymentPurpose purpose)
    {
        var due = await PendingAsync(purpose);
        await using var _ = due.App;
        var before = await OrderMoneyAsync(due);
        var txnRef = await OpenLinkAsync(due);

        Assert.Equal("97", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount, secret: "forged")));
        Assert.Equal("04", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount + 1000)));
        Assert.Equal("01", await SendIpnAsync(due.App, Ipn(txnRef + 999, due.Amount)));
        Assert.Equal(PaymentStatus.Pending, (await PaymentAsync(due)).PaymentStatus);

        Assert.Equal("00", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount)));
        var paidAt = (await PaymentAsync(due)).PaidAt;
        Assert.Equal("02", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount)));

        var payment = await PaymentAsync(due);
        Assert.Equal((PaymentStatus.Paid, paidAt), (payment.PaymentStatus, payment.PaidAt));
        Assert.Empty(await RefundsAsync(due));
        Assert.Equal(before, await OrderMoneyAsync(due));
    }

    // Link 1 báo lỗi, link 2 trả xong, rồi link 1 báo thành công: tiền thừa → một nghĩa vụ hoàn đúng giao dịch đó, gửi lại không ghi thêm
    [Theory]
    [MemberData(nameof(Purposes))]
    public async Task A_late_success_on_a_failed_link_after_payment_is_one_duplicate_refund(PaymentPurpose purpose)
    {
        var due = await PendingAsync(purpose);
        await using var _ = due.App;
        var first = await OpenLinkAsync(due);
        Assert.Equal("00", await SendIpnAsync(due.App, Ipn(first, due.Amount, code: "24")));

        var second = await OpenLinkAsync(due);
        Assert.Equal("00", await SendIpnAsync(due.App, Ipn(second, due.Amount, no: "88002")));

        Assert.Equal("02", await SendIpnAsync(due.App, Ipn(first, due.Amount, no: "88003")));
        Assert.Equal("02", await SendIpnAsync(due.App, Ipn(first, due.Amount, no: "88003")));

        var refund = Assert.Single(await RefundsAsync(due));
        Assert.Equal((PaymentRefundReason.DuplicatePayment, due.Amount, first), (refund.Reason, refund.Amount, refund.PaymentTransactionId!.Value));
        Assert.Equal(PaymentStatus.Paid, (await PaymentAsync(due)).PaymentStatus);
    }

    // Khoản đã hoàn (một phần) mà giao dịch cũ báo thành công: không được ghi đè thành Paid, không mất dấu tiền thừa
    [Fact]
    public async Task A_late_success_after_the_payment_was_refunded_keeps_the_refund_state_and_adds_a_duplicate_refund()
    {
        var due = await PendingAsync(PaymentPurpose.AfterSaleExchangeCharge);
        await using var _ = due.App;
        var first = await OpenLinkAsync(due);
        Assert.Equal("00", await SendIpnAsync(due.App, Ipn(first, due.Amount, code: "24")));
        var second = await OpenLinkAsync(due);
        Assert.Equal("00", await SendIpnAsync(due.App, Ipn(second, due.Amount, no: "88002")));

        await using (var db = due.App.CreateDbContext())
        {
            (await db.Payments.SingleAsync(x => x.Id == due.PaymentId)).PaymentStatus = PaymentStatus.PartiallyRefunded;
            await db.SaveChangesAsync();
        }

        Assert.Equal("02", await SendIpnAsync(due.App, Ipn(first, due.Amount, no: "88003")));

        Assert.Equal(PaymentStatus.PartiallyRefunded, (await PaymentAsync(due)).PaymentStatus);
        Assert.Equal(PaymentRefundReason.DuplicatePayment, Assert.Single(await RefundsAsync(due)).Reason);
    }

    // Admin đóng yêu cầu khi khách đang mở link: tiền về muộn (IPN hoặc QueryDR) phải có nghĩa vụ hoàn; không mở được link mới
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Money_arriving_after_the_request_was_closed_becomes_a_refund_obligation(bool viaQueryDr)
    {
        var due = await PendingAsync(PaymentPurpose.AfterSaleReturnShippingDifference);
        await using var _ = due.App;
        var txnRef = await OpenLinkAsync(due);
        var before = await OrderMoneyAsync(due);
        await CloseNotReturnedAsync(due);
        Assert.Empty(await RefundsAsync(due));   // chưa có tiền: chưa có gì để hoàn

        if (viaQueryDr)
        {
            await using (var db = due.App.CreateDbContext())
            {
                (await db.PaymentTransaction.SingleAsync(x => x.Id == txnRef)).CreatedAt = DateTime.UtcNow.AddMinutes(-30);
                await db.SaveChangesAsync();
            }
            var amount = ((long)(due.Amount * 100)).ToString();
            due.App.VnPayApi.Reply(r => Fakes.FakeVnPayApiHandler.Json(Fakes.FakeVnPayApiHandler.QueryDrResult(r, AppHarness.VnPayTestSecret, "00", "00", amount)));
            await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().ReconcileAfterSalePaymentAsync(due.PaymentId, DateTime.UtcNow));
        }
        else
            Assert.Equal("00", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount)));

        var refund = Assert.Single(await RefundsAsync(due));
        Assert.Equal((PaymentRefundReason.PaymentAfterCancellation, due.Amount, PaymentRefundStatus.Pending, txnRef),
            (refund.Reason, refund.Amount, refund.Status, refund.PaymentTransactionId!.Value));
        var payment = await PaymentAsync(due);
        Assert.Equal(PaymentStatus.Cancelled, payment.PaymentStatus);   // không tính là khoản đã thu của yêu cầu
        await using (var db = due.App.CreateDbContext())
            Assert.Equal(PaymentStatus.Paid, (await db.PaymentTransaction.AsNoTracking().SingleAsync(x => x.Id == txnRef)).PaymentStatus);
        Assert.Equal(before, await OrderMoneyAsync(due));

        // Gửi lại: không ghi thêm
        Assert.Equal("02", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount)));
        Assert.Single(await RefundsAsync(due));
    }

    [Fact]
    public async Task A_closed_request_opens_no_new_payment_link()
    {
        var due = await PendingAsync(PaymentPurpose.AfterSaleReturnShippingDifference);
        await using var _ = due.App;
        await CloseNotReturnedAsync(due);

        due.App.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => due.App.RunAsync(sp =>
            sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(due.AfterSaleId, "127.0.0.1")));
        await using var db = due.App.CreateDbContext();
        Assert.Empty(await db.PaymentTransaction.AsNoTracking().Where(x => x.PaymentId == due.PaymentId).ToListAsync());
    }

    // Admin miễn phần bù khi khách đang mở link: tiền về muộn → hoàn; không bị tính là phí đã thu (quyết toán không hoàn hai lần); mất IPN vẫn được đối soát
    [Fact]
    public async Task Money_for_a_waived_top_up_is_refunded_and_not_counted_as_collected()
    {
        var due = await PendingAsync(PaymentPurpose.AfterSaleReplacementShipping);
        await using var _ = due.App;
        var txnRef = await OpenLinkAsync(due);
        var replacement = Assert.Single((await due.App.RunAsync(sp => Logistics(sp).GetAsync(due.AfterSaleId, default))).Shipments,
            x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        await due.App.RunAsync(sp => Logistics(sp).ApproveShippingVarianceAsync(due.AfterSaleId, replacement.ShipmentId,
            new ApproveShippingVarianceDto { MaxLabelCost = 7m * TestFixtures.TestUsdToVndRate, Reason = "Shop chịu" }, default));
        Assert.Equal(PaymentStatus.Cancelled, (await PaymentAsync(due)).PaymentStatus);

        // Link của khoản đã miễn vẫn được worker hỏi khi hết hạn (không bỏ sót tiền)
        var later = DateTime.UtcNow.AddMinutes(30);
        Assert.Contains(due.PaymentId, await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().GetAfterSalePaymentIdsDueForReconcileAsync(later)));

        Assert.Equal("00", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount)));
        Assert.Equal(PaymentRefundReason.PaymentAfterCancellation, Assert.Single(await RefundsAsync(due)).Reason);
        Assert.Equal(PaymentStatus.Cancelled, (await PaymentAsync(due)).PaymentStatus);
        Assert.DoesNotContain(due.PaymentId, await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().GetAfterSalePaymentIdsDueForReconcileAsync(later)));

        // Quyết toán sau khi giao: đã thu 5 USD (khoản gộp), nhãn thật 5 USD → không hoàn dư
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(due.App, replacement);
        Assert.True(await AfterSaleLogisticsWorkflowTests.TrackAsync(due.App, tracking, ShipmentStatus.Delivered));
        await due.App.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using var db = due.App.CreateDbContext();
        Assert.False(await db.PaymentRefunds.AnyAsync(x => x.AfterSaleId == due.AfterSaleId && x.Reason == PaymentRefundReason.AfterSaleChargeOverpaid));
    }

    private static async Task<(Due Due, AfterSaleChargeLineDto Line)> StaleExchangeChargeAsync()
    {
        var due = await PendingAsync(PaymentPurpose.AfterSaleExchangeCharge);
        var line = Assert.Single((await due.App.RunAsync(sp => Logistics(sp).GetAsync(due.AfterSaleId, default))).ChargeLines);
        await using var db = due.App.CreateDbContext();
        (await db.Set<AfterSaleChargeLine>().SingleAsync(x => x.Id == line.Id)).QuotedAt = DateTime.UtcNow.AddHours(-25);
        await db.SaveChangesAsync();
        due.App.Carrier.RateTemplates = [("TestGround", "TestCarrier", 6.00m, 5)];
        return (due, line);
    }

    private static async Task<int> AddPendingTransactionAsync(Due due)
    {
        await using var db = due.App.CreateDbContext();
        var transaction = new PaymentTransaction { PaymentId = due.PaymentId, PaymentStatus = PaymentStatus.Pending, Amount = due.Amount, CreatedAt = DateTime.UtcNow };
        db.PaymentTransaction.Add(transaction);
        await db.SaveChangesAsync();
        return transaction.Id;
    }

    // Trong lúc báo lại phí (chờ hãng), request khác đã mở link theo giá cũ: giữ nguyên số tiền, nếu không khách trả xong lại thành "tiền sai số"
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refreshing_a_stale_quote_never_changes_a_charge_that_got_a_link_or_a_payment_meanwhile(bool paidMeanwhile)
    {
        var (due, line) = await StaleExchangeChargeAsync();
        await using var _ = due.App;
        due.App.Carrier.DuringRates = async () =>
        {
            due.App.Carrier.DuringRates = null;
            var txnRef = await AddPendingTransactionAsync(due);
            if (paidMeanwhile)
                Assert.Equal("00", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount)));
        };

        due.App.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => due.App.RunAsync(sp =>
            sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(due.AfterSaleId, "127.0.0.1")));

        var payment = await PaymentAsync(due);
        Assert.Equal((due.Amount, paidMeanwhile ? PaymentStatus.Paid : PaymentStatus.Pending), (payment.Amount, payment.PaymentStatus));
        await using var db = due.App.CreateDbContext();
        Assert.Equal(line.Amount, (await db.Set<AfterSaleChargeLine>().AsNoTracking().SingleAsync(x => x.Id == line.Id)).Amount);
        Assert.Equal(1, await db.PaymentTransaction.AsNoTracking().CountAsync(x => x.PaymentId == due.PaymentId));
        Assert.Empty(await RefundsAsync(due));
    }

    // Hoàn khoản thu after-sale (không phải tiền của đơn): đơn và payment của đơn giữ nguyên
    [Fact]
    public async Task Completing_a_refund_of_an_after_sale_charge_does_not_change_the_order_payment_status()
    {
        var due = await PendingAsync(PaymentPurpose.AfterSaleReturnShippingDifference);
        await using var _ = due.App;
        var before = await OrderMoneyAsync(due);
        await SendIpnAsync(due.App, Ipn(await OpenLinkAsync(due), due.Amount));
        await CloseNotReturnedAsync(due);   // AS1: nhãn chưa mua → hoàn khoản trả trước
        var refund = Assert.Single(await RefundsAsync(due));
        Assert.Equal(PaymentRefundReason.AfterSalePrepaymentUnused, refund.Reason);

        await due.App.ActAsAdminOperatorAsync(AdminId);
        var refunds = (IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();
        await due.App.RunAsync(sp => refunds(sp).ApproveAsync(refund.Id, null));
        await due.App.RunAsync(sp => refunds(sp).CompleteAsync(refund.Id, new CompletePaymentRefundDto { ProviderReference = "REF-1" }));

        Assert.Equal(PaymentStatus.Refunded, (await PaymentAsync(due)).PaymentStatus);
        Assert.Equal(before, await OrderMoneyAsync(due));
    }

    // Mua nhãn after-sale trùng: request 2 bị chặn khi request 1 đang chờ hãng; DB hỏng sau khi hãng bán → đối soát thu hồi, không mua lại, không giữ tồn hai lần
    [Fact]
    public async Task Replacement_label_is_bought_once_under_a_concurrent_request_and_a_database_failure()
    {
        var due = await PendingAsync(PaymentPurpose.AfterSaleExchangeCharge);
        await using var _ = due.App;
        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(due.App, due.AfterSaleId);
        var created = await due.App.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(due.AfterSaleId, default));
        var replacement = Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        var stock = await AfterSaleLogisticsWorkflowTests.StockAsync(due.App, 3, replacement.WarehouseId);
        var boughtBefore = due.App.Carrier.BuyRequests.Count;

        await due.App.RunAsync(sp => Packing(sp).EnsureShipmentScopeAsync(replacement.OrderId, replacement.WarehouseId, replacement.ShipmentId, default));
        var rates = await due.App.RunAsync(sp => Packing(sp).GetRatesAsync(replacement.ShipmentId, default));
        var rateId = rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId;
        var buy = () => due.App.RunAsync(sp => Packing(sp).BuyLabelAsync(replacement.ShipmentId, rateId, default));

        Exception? second = null;
        due.App.Carrier.DuringBuy = async () =>
        {
            due.App.Carrier.DuringBuy = null;
            second = await Record.ExceptionAsync(buy);
            due.App.SaveFailure.FailNextSave = true;
        };
        await Assert.ThrowsAsync<ConflictException>(buy);
        Assert.IsType<ConflictException>(second);
        Assert.Equal(boughtBefore + 1, due.App.Carrier.BuyRequests.Count);

        await Assert.ThrowsAsync<ConflictException>(buy);
        await using (var db = due.App.CreateDbContext())
        {
            (await db.Set<OrderWarehouseShipment>().SingleAsync(x => x.Id == replacement.ShipmentId)).UpdatedAt = DateTime.UtcNow.AddMinutes(-10);
            await db.SaveChangesAsync();
        }
        await due.App.RunAsync(sp => Packing(sp).ReconcileLabelPurchaseAsync(replacement.ShipmentId, default));

        Assert.Equal(boughtBefore + 1, due.App.Carrier.BuyRequests.Count);
        Assert.Equal(stock, await AfterSaleLogisticsWorkflowTests.StockAsync(due.App, 3, replacement.WarehouseId));
        await using var check = due.App.CreateDbContext();
        var shipment = await check.Set<OrderWarehouseShipment>().AsNoTracking().SingleAsync(x => x.Id == replacement.ShipmentId);
        Assert.Equal(LabelPurchaseStatus.Purchased, shipment.LabelPurchaseStatus);
        Assert.NotNull(shipment.ActualShippingRate);   // quyết toán đọc giá nhãn thật
    }

    private static async Task<bool> ReconcileTrackingAsync(AppHarness app, string tracking, ShipmentStatus status)
    {
        app.Tracking.Statuses[tracking] = status;
        var reconcile = (IServiceProvider sp) => sp.GetRequiredService<ITrackingReconcileService>();
        var due = await app.RunAsync(sp => reconcile(sp).GetDueAsync(0, DateTime.UtcNow.AddHours(7), 50, default));
        return await app.RunAsync(sp => reconcile(sp).ReconcileAsync(Assert.Single(due, x => x.TrackingNumber == tracking), default));
    }

    // Mất mọi callback (live GHN staging 2026-11-02): đối soát thấy thẳng Delivered, chưa qua InTransit → vẫn ghi nhận khách đã bàn giao, kho nhận được
    [Fact]
    public async Task Tracking_reconcile_finishes_a_return_parcel_whose_callbacks_were_all_lost()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        var shipment = Assert.Single((await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default))).Shipments);
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, shipment);

        Assert.True(await ReconcileTrackingAsync(app, tracking, ShipmentStatus.Delivered));

        await using (var db = app.CreateDbContext())
            Assert.NotNull((await db.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == afterSaleId)).ReturnHandedOverAt);
        var received = await app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(afterSaleId, null, default));
        Assert.NotNull(received.ReturnReceivedAt);
    }

    [Fact]
    public async Task Tracking_reconcile_completes_a_replacement_parcel_and_settles_the_charge_once()
    {
        var due = await PendingAsync(PaymentPurpose.AfterSaleExchangeCharge);
        await using var _ = due.App;
        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(due.App, due.AfterSaleId);
        var created = await due.App.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(due.AfterSaleId, default));
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(due.App, Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement));

        Assert.True(await ReconcileTrackingAsync(due.App, tracking, ShipmentStatus.Delivered));
        await due.App.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

        var view = await due.App.RunAsync(sp => Logistics(sp).GetAsync(due.AfterSaleId, default));
        Assert.Equal(AfterSaleRequestStatus.Completed, view.Status);
        Assert.Equal(ShippingVarianceKind.Settled, Assert.Single(view.ShippingVariances).Kind);
    }

    [Fact]
    public async Task Tracking_reconcile_completes_a_send_back_parcel()
    {
        var due = await PendingAsync(PaymentPurpose.AfterSaleShipping);
        await using var _ = due.App;
        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(due.App, due.AfterSaleId);
        var created = await due.App.RunAsync(sp => Logistics(sp).CreateSendBackShipmentAsync(due.AfterSaleId, default));
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(due.App, Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.SendBack));

        Assert.True(await ReconcileTrackingAsync(due.App, tracking, ShipmentStatus.Delivered));

        Assert.Equal(AfterSaleRequestStatus.Completed, (await due.App.RunAsync(sp => Logistics(sp).GetAsync(due.AfterSaleId, default))).Status);
    }
}
