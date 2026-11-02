using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Luật nghĩa vụ thu theo từng loại khoản + đua giữa việc đóng yêu cầu và IPN
public class AfterSaleChargeObligationRulesTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;
    private const decimal Amount = 100m;

    private static readonly Dictionary<PaymentPurpose, AfterSaleChargeFacts> Valid = new()
    {
        [PaymentPurpose.AfterSaleReturnShippingDifference] = new()
        {
            RequestStatus = AfterSaleRequestStatus.Approved, Inspection = InspectionStatus.Pending,
            CustomerPaysReturnShipping = true, ReturnShippingDifferenceAmount = Amount
        },
        [PaymentPurpose.AfterSaleShipping] = new()
        {
            RequestStatus = AfterSaleRequestStatus.Approved, Inspection = InspectionStatus.Rejected, SendBackShippingAmount = Amount
        },
        [PaymentPurpose.AfterSalePriceGap] = new()
        {
            RequestStatus = AfterSaleRequestStatus.Approved, Type = AfterSaleType.Exchange, Inspection = InspectionStatus.Approved, PriceGapAmount = Amount
        },
        [PaymentPurpose.AfterSaleExchangeCharge] = new()
        {
            RequestStatus = AfterSaleRequestStatus.Approved, Type = AfterSaleType.Exchange, Inspection = InspectionStatus.Approved,
            CustomerPaysReplacementShipping = true, ExchangeChargeAmount = Amount, ChargeLinesTotal = Amount
        },
        [PaymentPurpose.AfterSaleReplacementShipping] = new()
        {
            RequestStatus = AfterSaleRequestStatus.Approved, Type = AfterSaleType.Exchange, Inspection = InspectionStatus.Approved, ChargeLinesTotal = Amount
        }
    };

    private static string? Check(PaymentPurpose purpose, AfterSaleChargeFacts facts, decimal amount = Amount) =>
        AfterSaleChargeObligationRules.WhyNotCollectible(purpose, amount, facts);

    // Loại khoản mới mà chưa có luật thì không thu được, và test này đỏ để nhắc thêm luật
    [Fact]
    public void Every_after_sale_purpose_has_its_own_rule_and_anything_else_is_refused()
    {
        foreach (var purpose in Enum.GetValues<PaymentPurpose>().Where(x => x != PaymentPurpose.Order))
        {
            Assert.True(Valid.ContainsKey(purpose), $"{purpose} chưa có luật");
            Assert.Null(Check(purpose, Valid[purpose]));
        }
        Assert.NotNull(Check(PaymentPurpose.Order, Valid[PaymentPurpose.AfterSalePriceGap]));
        Assert.NotNull(Check((PaymentPurpose)999, Valid[PaymentPurpose.AfterSalePriceGap]));
    }

    public static TheoryData<PaymentPurpose> Purposes => new()
    {
        PaymentPurpose.AfterSaleReturnShippingDifference, PaymentPurpose.AfterSaleShipping, PaymentPurpose.AfterSalePriceGap,
        PaymentPurpose.AfterSaleExchangeCharge, PaymentPurpose.AfterSaleReplacementShipping
    };

    [Theory]
    [MemberData(nameof(Purposes))]
    public void Every_charge_needs_an_open_request_and_the_locked_amount(PaymentPurpose purpose)
    {
        foreach (var status in Enum.GetValues<AfterSaleRequestStatus>().Where(x => x != AfterSaleRequestStatus.Approved))
            Assert.NotNull(Check(purpose, Valid[purpose] with { RequestStatus = status }));

        Assert.NotNull(Check(purpose, Valid[purpose], amount: Amount + 1));
    }

    public static TheoryData<PaymentPurpose, AfterSaleChargeFacts> OutOfStep => new()
    {
        // Trả trước phí gửi trả: hàng đã đi, đã có nhãn, kiểm định xong, khách không chịu phí
        { PaymentPurpose.AfterSaleReturnShippingDifference, Valid[PaymentPurpose.AfterSaleReturnShippingDifference] with { ReturnOnItsWay = true } },
        { PaymentPurpose.AfterSaleReturnShippingDifference, Valid[PaymentPurpose.AfterSaleReturnShippingDifference] with { ReturnLabelHeld = true } },
        { PaymentPurpose.AfterSaleReturnShippingDifference, Valid[PaymentPurpose.AfterSaleReturnShippingDifference] with { Inspection = InspectionStatus.Approved } },
        { PaymentPurpose.AfterSaleReturnShippingDifference, Valid[PaymentPurpose.AfterSaleReturnShippingDifference] with { CustomerPaysReturnShipping = false } },
        // Phí gửi lại: kiểm định đạt / chưa kiểm định, hàng đã gửi lại
        { PaymentPurpose.AfterSaleShipping, Valid[PaymentPurpose.AfterSaleShipping] with { Inspection = InspectionStatus.Approved } },
        { PaymentPurpose.AfterSaleShipping, Valid[PaymentPurpose.AfterSaleShipping] with { Inspection = InspectionStatus.Pending } },
        { PaymentPurpose.AfterSaleShipping, Valid[PaymentPurpose.AfterSaleShipping] with { SendBackCreated = true } },
        // Chênh lệch: không phải đổi hàng, kiểm định không đạt, đã xử lý, hàng đổi đã tạo
        { PaymentPurpose.AfterSalePriceGap, Valid[PaymentPurpose.AfterSalePriceGap] with { Type = AfterSaleType.Return } },
        { PaymentPurpose.AfterSalePriceGap, Valid[PaymentPurpose.AfterSalePriceGap] with { Inspection = InspectionStatus.Rejected } },
        { PaymentPurpose.AfterSalePriceGap, Valid[PaymentPurpose.AfterSalePriceGap] with { PriceGapProcessed = true } },
        { PaymentPurpose.AfterSalePriceGap, Valid[PaymentPurpose.AfterSalePriceGap] with { ReplacementCreated = true } },
        // Khoản gộp: hàng đổi đã tạo, khách không chịu phí, các dòng không khớp số đã báo
        { PaymentPurpose.AfterSaleExchangeCharge, Valid[PaymentPurpose.AfterSaleExchangeCharge] with { ReplacementCreated = true } },
        { PaymentPurpose.AfterSaleExchangeCharge, Valid[PaymentPurpose.AfterSaleExchangeCharge] with { CustomerPaysReplacementShipping = false } },
        { PaymentPurpose.AfterSaleExchangeCharge, Valid[PaymentPurpose.AfterSaleExchangeCharge] with { ChargeLinesTotal = Amount - 1 } },
        // Phần bù: nhãn của vận đơn đã mua, kiểm định không đạt
        { PaymentPurpose.AfterSaleReplacementShipping, Valid[PaymentPurpose.AfterSaleReplacementShipping] with { TopUpLabelBought = true } },
        { PaymentPurpose.AfterSaleReplacementShipping, Valid[PaymentPurpose.AfterSaleReplacementShipping] with { Inspection = InspectionStatus.Rejected } }
    };

    [Theory]
    [MemberData(nameof(OutOfStep))]
    public void A_charge_out_of_step_with_its_business_state_is_not_collectible(PaymentPurpose purpose, AfterSaleChargeFacts facts) =>
        Assert.NotNull(Check(purpose, facts));

    // ---------- Luồng thật ----------

    private static IAfterSaleLogisticsService Logistics(IServiceProvider sp) => sp.GetRequiredService<IAfterSaleLogisticsService>();

    private sealed record Due(AppHarness App, int AfterSaleId, int PaymentId, decimal Amount);

    // Yêu cầu đổi vì đổi ý, khách chưa trả trước phí gửi trả
    private static async Task<Due> PrepaymentDueAsync()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);
        var shipment = Assert.Single((await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default))).Shipments);
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, shipment));
        await using var db = app.CreateDbContext();
        var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.AfterSaleId == afterSaleId);
        return new Due(app, afterSaleId, payment.Id, payment.Amount);
    }

    private static async Task<int> OpenLinkAsync(Due due)
    {
        due.App.ActAs(CustomerId, "Customer");
        var url = await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(due.AfterSaleId, "127.0.0.1"));
        await due.App.ActAsAdminOperatorAsync(AdminId);
        var query = new Uri(url).Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1]));
        return int.Parse(query["vnp_TxnRef"]);
    }

    private static async Task<string> SendIpnAsync(Due due, int txnRef)
    {
        var ipn = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = "HARNESS1",
            ["vnp_TxnRef"] = txnRef.ToString(),
            ["vnp_Amount"] = ((long)(due.Amount * 100)).ToString(),
            ["vnp_ResponseCode"] = "00",
            ["vnp_TransactionStatus"] = "00",
            ["vnp_TransactionNo"] = "99001"
        };
        var signed = ipn.Append(new(VnPaySignature.SecureHashKey, VnPaySignature.Sign(VnPaySignature.BuildQuery(ipn), AppHarness.VnPayTestSecret))).ToList();
        return (await due.App.RunAsync(sp => sp.GetRequiredService<IVnPayService>().HandleIpnAsync(signed))).RspCode;
    }

    private static async Task MakeOverdueAsync(Due due)
    {
        await using var db = due.App.CreateDbContext();
        (await db.Set<AfterSales>().SingleAsync(x => x.Id == due.AfterSaleId)).ReturnHandoverDeadline = DateTime.UtcNow.AddDays(-1);
        await db.SaveChangesAsync();
    }

    private static Task CloseAsync(Due due) =>
        due.App.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().CloseNotReturnedAsync(due.AfterSaleId, "Khách không gửi", default));

    private static async Task<(es.Payment Payment, List<PaymentRefund> Refunds, AfterSaleRequestStatus Status)> StateAsync(Due due)
    {
        await using var db = due.App.CreateDbContext();
        return (await db.Payments.AsNoTracking().SingleAsync(x => x.Id == due.PaymentId),
            await db.PaymentRefunds.AsNoTracking().Where(x => x.PaymentId == due.PaymentId).ToListAsync(),
            (await db.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == due.AfterSaleId)).AfterSaleRequestStatus);
    }

    // Đóng ghi trước, IPN đã đọc "còn hiệu lực" và đang ghi: IPN thua (cổng gửi lại), lần sau thành nghĩa vụ hoàn
    [Fact]
    public async Task Close_winning_over_an_ipn_being_written_ends_in_a_refund_obligation()
    {
        var due = await PrepaymentDueAsync();
        await using var _ = due.App;
        var txnRef = await OpenLinkAsync(due);
        await MakeOverdueAsync(due);

        due.App.SaveFailure.BeforeNextSave = () => CloseAsync(due);
        Assert.Equal("99", await SendIpnAsync(due, txnRef));

        var state = await StateAsync(due);
        Assert.Equal((AfterSaleRequestStatus.ClosedNotReturned, PaymentStatus.Cancelled), (state.Status, state.Payment.PaymentStatus));
        Assert.Empty(state.Refunds);

        Assert.Equal("00", await SendIpnAsync(due, txnRef));
        state = await StateAsync(due);
        Assert.Equal(PaymentStatus.Cancelled, state.Payment.PaymentStatus);
        var refund = Assert.Single(state.Refunds);
        Assert.Equal((PaymentRefundReason.PaymentAfterCancellation, due.Amount), (refund.Reason, refund.Amount));
    }

    // IPN ghi trước, việc đóng đã đọc khoản còn Pending: việc đóng thua, tự đọc lại thấy tiền đã về → hoàn khoản trả trước
    [Fact]
    public async Task Ipn_winning_over_a_close_being_written_ends_in_a_refund_obligation()
    {
        var due = await PrepaymentDueAsync();
        await using var _ = due.App;
        var txnRef = await OpenLinkAsync(due);
        await MakeOverdueAsync(due);

        string? ipnCode = null;
        due.App.TransactionHook.BeforeNextTransaction = async () => ipnCode = await SendIpnAsync(due, txnRef);
        await CloseAsync(due);

        Assert.Equal("00", ipnCode);
        var state = await StateAsync(due);
        Assert.Equal((AfterSaleRequestStatus.ClosedNotReturned, PaymentStatus.Paid), (state.Status, state.Payment.PaymentStatus));
        var refund = Assert.Single(state.Refunds);
        Assert.Equal((PaymentRefundReason.AfterSalePrepaymentUnused, due.Amount), (refund.Reason, refund.Amount));
    }

    // Số tiền không còn khớp số đã chốt: không mở link; tiền đã về theo số đó → tiền thừa, không phải thanh toán hợp lệ
    [Fact]
    public async Task A_charge_not_matching_the_locked_amount_opens_no_link_and_late_money_is_refunded()
    {
        var due = await PrepaymentDueAsync();
        await using var _ = due.App;
        var txnRef = await OpenLinkAsync(due);
        var changed = due.Amount + 1000m;
        await using (var db = due.App.CreateDbContext())
        {
            (await db.Payments.SingleAsync(x => x.Id == due.PaymentId)).Amount = changed;
            (await db.PaymentTransaction.SingleAsync(x => x.Id == txnRef)).Amount = changed;
            await db.SaveChangesAsync();
        }

        due.App.ActAs(CustomerId, "Customer");
        Assert.Contains("không khớp", (await Assert.ThrowsAsync<BadRequestException>(() => due.App.RunAsync(sp =>
            sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(due.AfterSaleId, "127.0.0.1")))).Message);
        await due.App.ActAsAdminOperatorAsync(AdminId);

        Assert.Equal("00", await SendIpnAsync(due with { Amount = changed }, txnRef));
        var state = await StateAsync(due);
        Assert.Equal(PaymentStatus.Cancelled, state.Payment.PaymentStatus);
        var refund = Assert.Single(state.Refunds);
        Assert.Equal((PaymentRefundReason.PaymentAfterCancellation, changed), (refund.Reason, refund.Amount));
    }

    // Yêu cầu vẫn mở nhưng nghĩa vụ đã hết: nhãn gửi trả đã có → không thu khoản trả trước nữa, dù RequestStatus vẫn là Approved
    [Fact]
    public async Task A_prepayment_is_no_longer_collectible_once_the_return_label_exists_even_though_the_request_is_approved()
    {
        var due = await PrepaymentDueAsync();
        await using var _ = due.App;
        var txnRef = await OpenLinkAsync(due);
        await using (var db = due.App.CreateDbContext())
        {
            (await db.Set<OrderWarehouseShipment>().SingleAsync(x => x.AftersaleId == due.AfterSaleId)).LabelPurchaseStatus = LabelPurchaseStatus.Purchased;
            await db.SaveChangesAsync();
        }

        Assert.Equal("00", await SendIpnAsync(due, txnRef));

        var state = await StateAsync(due);
        Assert.Equal((AfterSaleRequestStatus.Approved, PaymentStatus.Cancelled), (state.Status, state.Payment.PaymentStatus));
        Assert.Equal(PaymentRefundReason.PaymentAfterCancellation, Assert.Single(state.Refunds).Reason);
    }

    // Yêu cầu đổi trạng thái → khoản Pending hết hiệu lực được dọn (outbox), lặp lại không sao; link đang mở vẫn được đối soát
    [Fact]
    public async Task A_status_change_releases_pending_charges_that_are_no_longer_collectible()
    {
        var due = await PrepaymentDueAsync();
        await using var _ = due.App;
        await OpenLinkAsync(due);
        await using (var db = due.App.CreateDbContext())
        {
            (await db.Set<AfterSales>().SingleAsync(x => x.Id == due.AfterSaleId)).AfterSaleRequestStatus = AfterSaleRequestStatus.Completed;
            await db.SaveChangesAsync();
        }

        var handler = (IServiceProvider sp) => ActivatorUtilities.CreateInstance<ReleaseUncollectibleChargesHandler>(sp);
        var changed = new AfterSaleStatusChanged(due.AfterSaleId, AfterSaleRequestStatus.Approved, AfterSaleRequestStatus.Completed);
        await due.App.RunAsync(sp => handler(sp).HandleAsync(changed, default));
        await due.App.RunAsync(sp => handler(sp).HandleAsync(changed, default));

        Assert.Equal(PaymentStatus.Cancelled, (await StateAsync(due)).Payment.PaymentStatus);
        Assert.Contains(due.PaymentId, await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().GetAfterSalePaymentIdsDueForReconcileAsync(DateTime.UtcNow.AddMinutes(30))));
    }
}
