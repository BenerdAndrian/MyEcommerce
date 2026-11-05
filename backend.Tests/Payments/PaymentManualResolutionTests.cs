using backend.Tests.Infrastructure;
using backend.Tests.Workflows;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Payments;

// Luật 65 (user 2026-11-05): Admin đóng tay khoản thanh toán online kẹt (đối soát đã đánh dấu cần xem xét):
// "chưa trả" → đơn hủy như hết hạn / khoản đổi trả đóng link; "đã trả" (mã cổng + số tiền khớp) → ghi nhận như IPN.
// Mọi lần đóng có nhật ký bất biến; tiền về muộn sau khi đóng "chưa trả" → nghĩa vụ hoàn (luồng có sẵn).
public class PaymentManualResolutionTests
{
    private const int AdminId = 1;
    private const string Reason = "Đã kiểm trên cổng merchant VNPay: không có giao dịch thành công.";

    private static IPaymentManualResolutionService Manual(IServiceProvider sp) => sp.GetRequiredService<IPaymentManualResolutionService>();

    private static async Task<int> FlagForReviewAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        var payment = await db.Payments.SingleAsync(x => x.OrderId == orderId && x.AfterSaleId == null);
        payment.ReconcileAttempts = 6;
        payment.LastReconcileResult = "txn: unsigned 99";
        payment.ReconcileReviewRequiredAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return payment.Id;
    }

    [Fact]
    public void Rules()
    {
        Assert.NotNull(PaymentManualRules.ValidateReason("ngắn"));
        Assert.Null(PaymentManualRules.ValidateReason(Reason));
        var txn = new PaymentTransaction { Id = 7, PaymentId = 3, Amount = 100_000, PaymentStatus = PaymentStatus.Failed };
        Assert.Null(PaymentManualRules.ValidatePaid(txn, 3, "14512345", 100_000));
        Assert.Contains("khớp", PaymentManualRules.ValidatePaid(txn, 3, "14512345", 99_000));
        Assert.Contains("không thuộc", PaymentManualRules.ValidatePaid(txn, 4, "14512345", 100_000));
        Assert.Contains("mã giao dịch", PaymentManualRules.ValidatePaid(txn, 3, " ", 100_000));
        Assert.NotNull(PaymentManualRules.WhyNotClosable(new es.Payment { PaymentStatus = PaymentStatus.Pending }));
        Assert.Null(PaymentManualRules.WhyNotClosable(new es.Payment { PaymentStatus = PaymentStatus.Pending, ReconcileReviewRequiredAt = DateTime.UtcNow }));
    }

    [Fact]
    public async Task Stuck_order_payment_closed_as_not_paid_cancels_the_order_and_late_money_becomes_a_refund()
    {
        var placed = await UnpaidOrderQueryDrWorkflowTests.PlaceExpiredVnPayOrderAsync();
        await using var app = placed.App;
        await app.ActAsAdminOperatorAsync(AdminId);
        int paymentId;
        await using (var db = app.CreateDbContext())
            paymentId = (await db.Payments.SingleAsync(x => x.OrderId == placed.OrderId)).Id;

        // Chưa đánh dấu cần xem xét → không đóng tay được
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Manual(sp).CloseNotPaidAsync(paymentId, new() { Reason = Reason })));
        await FlagForReviewAsync(app, placed.OrderId);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Manual(sp).CloseNotPaidAsync(paymentId, new() { Reason = "ngắn" })));

        var row = await app.RunAsync(sp => Manual(sp).CloseNotPaidAsync(paymentId, new() { Reason = Reason }));
        Assert.Equal((PaymentManualOutcome.NotPaid, PaymentStatus.Pending, PaymentStatus.Failed), (row.Outcome, row.StatusBefore, row.StatusAfter));
        Assert.Equal("admin", row.ActorName);

        await using (var db = app.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
            var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.Id == paymentId);
            Assert.Equal(OrderFulfillmentStatus.Cancelled, order.OrderFulfillmentStatus);
            Assert.Equal(PaymentStatus.Failed, payment.PaymentStatus);
            Assert.Null(payment.ReconcileReviewRequiredAt);
            Assert.Equal(PaymentStatus.Failed, (await db.PaymentTransaction.AsNoTracking().SingleAsync(x => x.Id == placed.TxnRef)).PaymentStatus);
            Assert.True(await db.Set<OrderAuditEntry>().AnyAsync(x => x.OrderId == placed.OrderId && x.ActorUserId == AdminId && x.Reason!.Contains("Admin đóng tay")));
        }

        // Đóng lần nữa → 409 (khoản không còn chờ)
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Manual(sp).CloseNotPaidAsync(paymentId, new() { Reason = Reason })));

        // Cổng báo đã thu tiền sau đó (cùng đường với IPN) → nghĩa vụ hoàn, đơn vẫn hủy
        await app.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().RecordConfirmedPaymentAsync(placed.TxnRef, "LATE-1"));
        await using (var db = app.CreateDbContext())
        {
            var refund = Assert.Single(await db.PaymentRefunds.AsNoTracking().ToListAsync());
            Assert.Equal(PaymentRefundReason.PaymentAfterCancellation, refund.Reason);
            Assert.Equal(OrderFulfillmentStatus.Cancelled, (await db.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId)).OrderFulfillmentStatus);
        }
    }

    [Fact]
    public async Task Stuck_order_payment_closed_as_paid_needs_the_exact_amount_and_is_recorded_once()
    {
        var placed = await UnpaidOrderQueryDrWorkflowTests.PlaceExpiredVnPayOrderAsync();
        await using var app = placed.App;
        await app.ActAsAdminOperatorAsync(AdminId);
        var paymentId = await FlagForReviewAsync(app, placed.OrderId);
        decimal amount;
        await using (var db = app.CreateDbContext())
            amount = (await db.PaymentTransaction.AsNoTracking().SingleAsync(x => x.Id == placed.TxnRef)).Amount;

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Manual(sp).ClosePaidAsync(paymentId,
            new() { TransactionId = placed.TxnRef, ProviderTransactionNo = "14512345", Amount = amount - 1, Reason = Reason })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Manual(sp).ClosePaidAsync(paymentId,
            new() { TransactionId = placed.TxnRef + 999, ProviderTransactionNo = "14512345", Amount = amount, Reason = Reason })));

        var row = await app.RunAsync(sp => Manual(sp).ClosePaidAsync(paymentId,
            new() { TransactionId = placed.TxnRef, ProviderTransactionNo = "14512345", Amount = amount, Reason = "Cổng merchant: giao dịch 14512345 thành công." }));
        Assert.Equal((PaymentManualOutcome.Paid, PaymentStatus.Paid, "14512345"), (row.Outcome, row.StatusAfter, row.ProviderTransactionNo));

        await using (var db = app.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
            Assert.Equal((PaymentStatus.Paid, OrderFulfillmentStatus.PendingConfirmation), (order.PaymentStatus, order.OrderFulfillmentStatus));
            Assert.Equal("14512345", (await db.Payments.AsNoTracking().SingleAsync(x => x.Id == paymentId)).ProviderTransactionId);
        }

        // IPN tới sau cho cùng giao dịch → đã xử lý, không ghi lần hai, không sinh khoản hoàn
        await app.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().RecordConfirmedPaymentAsync(placed.TxnRef, "14512345"));
        await using (var db = app.CreateDbContext())
        {
            Assert.Empty(await db.PaymentRefunds.ToListAsync());
            Assert.Single(await db.Set<PaymentManualResolution>().ToListAsync());
        }
        Assert.Single(await app.RunAsync(sp => Manual(sp).HistoryAsync(paymentId)));
    }

    [Fact]
    public async Task Stuck_after_sale_charge_closed_as_not_paid_closes_old_links_and_customer_can_pay_again()
    {
        var due = await AfterSalePaymentReconcileTests.PricierExchangeAwaitingPaymentAsync();
        await using var app = due.App;
        var txnRef = await AfterSalePaymentReconcileTests.OpenLinkAsync(due);
        await using (var db = app.CreateDbContext())
        {
            var payment = await db.Payments.SingleAsync(x => x.Id == due.PaymentId);
            payment.ReconcileAttempts = 6;
            payment.ReconcileReviewRequiredAt = DateTime.UtcNow;
            foreach (var txn in db.PaymentTransaction.Where(x => x.PaymentId == due.PaymentId))
                txn.CreatedAt = DateTime.UtcNow.AddMinutes(-60);
            await db.SaveChangesAsync();
        }

        var row = await app.RunAsync(sp => Manual(sp).CloseNotPaidAsync(due.PaymentId, new() { Reason = Reason }));
        Assert.Equal((PaymentStatus.Pending, PaymentStatus.Pending), (row.StatusBefore, row.StatusAfter));
        await using (var db = app.CreateDbContext())
        {
            Assert.Equal(PaymentStatus.Failed, (await db.PaymentTransaction.AsNoTracking().SingleAsync(x => x.Id == txnRef)).PaymentStatus);
            var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.Id == due.PaymentId);
            Assert.Null(payment.ReconcileReviewRequiredAt);
            // Khoản đổi trả không làm đổi thanh toán của đơn gốc
            var orderPayment = await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == due.OrderId && x.AfterSaleId == null);
            Assert.Equal(PaymentStatus.Paid, orderPayment.PaymentStatus);
        }

        // Khách tạo được link mới
        var newTxn = await AfterSalePaymentReconcileTests.OpenLinkAsync(due);
        Assert.NotEqual(txnRef, newTxn);
    }

    [Fact]
    public async Task Only_admins_close_stuck_payments()
    {
        await using var app = await AppHarness.StartHttpAsync();
        app.ActAs(3, "Customer");
        var response = await app.Http.PostAsJsonAsync("/api/admin/payments/reconciliation/payments/1/close-not-paid", new { reason = Reason });
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
    }
}
