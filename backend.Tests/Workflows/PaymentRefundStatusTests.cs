using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Trạng thái thanh toán phản ánh đúng số đã hoàn: mọi lý do hoàn cộng dồn, đơn nhiều phần tính theo tất cả các phần
public class PaymentRefundStatusTests
{
    [Theory]
    [InlineData(PaymentRefundReason.DuplicatePayment, false)]
    [InlineData(PaymentRefundReason.SupersededAmount, false)]
    [InlineData(PaymentRefundReason.AfterSaleExchangeGap, true)]
    [InlineData(PaymentRefundReason.FailedDelivery, true)]
    [InlineData(PaymentRefundReason.PosLineCancelled, true)]
    public void Only_extra_money_from_another_transaction_does_not_count(PaymentRefundReason reason, bool counts) =>
        Assert.Equal(counts, PaymentRefundStatusRules.CountsAgainstPayment(reason));

    [Fact]
    public void Every_other_reason_counts_so_a_new_reason_needs_no_change()
    {
        foreach (var reason in Enum.GetValues<PaymentRefundReason>().Except([PaymentRefundReason.DuplicatePayment, PaymentRefundReason.SupersededAmount]))
            Assert.True(PaymentRefundStatusRules.CountsAgainstPayment(reason));
    }

    [Theory]
    [InlineData(new[] { PaymentStatus.Paid }, PaymentStatus.Paid)]
    [InlineData(new[] { PaymentStatus.PartiallyRefunded }, PaymentStatus.PartiallyRefunded)]
    [InlineData(new[] { PaymentStatus.Refunded }, PaymentStatus.Refunded)]
    [InlineData(new[] { PaymentStatus.Refunded, PaymentStatus.Paid }, PaymentStatus.PartiallyRefunded)]
    [InlineData(new[] { PaymentStatus.Refunded, PaymentStatus.Refunded }, PaymentStatus.Refunded)]
    [InlineData(new[] { PaymentStatus.Refunded, PaymentStatus.Pending }, PaymentStatus.Refunded)]   // phần chưa thu không tính
    public void Order_status_comes_from_all_its_payments(PaymentStatus[] payments, PaymentStatus expected) =>
        Assert.Equal(expected, PaymentRefundStatusRules.ForOrder(payments));

    [Fact]
    public void An_order_without_received_money_keeps_its_status() =>
        Assert.Null(PaymentRefundStatusRules.ForOrder([PaymentStatus.Pending, PaymentStatus.Failed]));

    private static async Task<int> AddRefundAsync(AppHarness app, es.Payment payment, decimal amount, PaymentRefundReason reason, string key)
    {
        await using var db = app.CreateDbContext();
        var refund = new PaymentRefund
        {
            PaymentId = payment.Id, OrderId = payment.OrderId, Amount = amount, OtherAmount = amount, Currency = "VND", Reason = reason, IdempotencyKey = key
        };
        db.PaymentRefunds.Add(refund);
        await db.SaveChangesAsync();
        return refund.Id;
    }

    private static async Task CompleteAsync(AppHarness app, int refundId)
    {
        var refunds = (IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();
        await app.RunAsync(sp => refunds(sp).ApproveAsync(refundId, null));
        await app.RunAsync(sp => refunds(sp).CompleteAsync(refundId, new CompletePaymentRefundDto { ProviderReference = $"REF-{refundId}" }));
    }

    private static async Task<(PaymentStatus Payment, PaymentStatus Order)> StatusAsync(AppHarness app, int paymentId, int orderId)
    {
        await using var db = app.CreateDbContext();
        return ((await db.Payments.AsNoTracking().SingleAsync(x => x.Id == paymentId)).PaymentStatus,
            (await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId)).PaymentStatus);
    }

    // Hai lý do khác nhau cộng đủ tiền: trước đây dừng ở PartiallyRefunded vì lý do đầu không được tính
    [Fact]
    public async Task Refunds_for_different_reasons_adding_up_to_the_full_amount_end_as_refunded()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await app.ActAsAdminOperatorAsync(1);
        es.Payment payment;
        await using (var db = app.CreateDbContext())
            payment = await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == orderId && x.AfterSaleId == null);
        var part = payment.Amount - 1000m;

        await CompleteAsync(app, await AddRefundAsync(app, payment, part, PaymentRefundReason.AfterSaleExchangeGap, "t:gap"));
        Assert.Equal((PaymentStatus.PartiallyRefunded, PaymentStatus.PartiallyRefunded), await StatusAsync(app, payment.Id, orderId));

        await CompleteAsync(app, await AddRefundAsync(app, payment, 1000m, PaymentRefundReason.FailedDelivery, "t:failed"));
        Assert.Equal((PaymentStatus.Refunded, PaymentStatus.Refunded), await StatusAsync(app, payment.Id, orderId));
    }

    // Đơn hai phần thanh toán: hoàn hết một phần chưa phải đơn đã hoàn hết (dev DB 2026-11-02: đơn 1018, 6058, 6074, 6090, 6094)
    [Fact]
    public async Task Refunding_one_part_of_a_split_payment_leaves_the_order_partially_refunded()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await app.ActAsAdminOperatorAsync(1);
        es.Payment first, second;
        await using (var db = app.CreateDbContext())
        {
            first = await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == orderId && x.AfterSaleId == null);
            second = new es.Payment
            {
                OrderId = orderId, PaymentMethodId = first.PaymentMethodId, Amount = 5000m, PaymentStatus = PaymentStatus.Paid, CreatedAt = DateTime.UtcNow
            };
            db.Payments.Add(second);
            await db.SaveChangesAsync();
        }

        await CompleteAsync(app, await AddRefundAsync(app, second, second.Amount, PaymentRefundReason.PosLineCancelled, "t:second"));
        Assert.Equal((PaymentStatus.Refunded, PaymentStatus.PartiallyRefunded), await StatusAsync(app, second.Id, orderId));

        await CompleteAsync(app, await AddRefundAsync(app, first, first.Amount, PaymentRefundReason.OrderCancelled, "t:first"));
        Assert.Equal((PaymentStatus.Refunded, PaymentStatus.Refunded), await StatusAsync(app, first.Id, orderId));
    }

    // Tiền thừa của giao dịch khác không làm đổi trạng thái tiền của khoản
    [Fact]
    public async Task A_duplicate_payment_refund_does_not_change_the_status()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await app.ActAsAdminOperatorAsync(1);
        es.Payment payment;
        await using (var db = app.CreateDbContext())
            payment = await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == orderId && x.AfterSaleId == null);

        await CompleteAsync(app, await AddRefundAsync(app, payment, payment.Amount, PaymentRefundReason.DuplicatePayment, "t:dup"));

        Assert.Equal((PaymentStatus.Paid, PaymentStatus.Paid), await StatusAsync(app, payment.Id, orderId));
    }
}
