using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Payments;

// COD (design/cod.md §2.6, 2026-11-06): đơn COD không có cổng để hoàn về giao dịch gốc → khoản hoàn phải chuyển khoản,
// khách (hoặc Admin) nhập tài khoản nhận; khoản hoàn về cổng (VNPay) thì không đổi hướng được.
public class CodRefundRecipientTests
{
    private const int CustomerId = 3;

    private static async Task<int> RefundAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        var payment = await db.Set<es.Payment>().SingleAsync(x => x.OrderId == orderId);
        var refund = new PaymentRefund
        {
            PaymentId = payment.Id, OrderId = orderId, Amount = 50_000m, ProductAmount = 50_000m, Currency = "VND",
            Reason = PaymentRefundReason.OrderCancelled, Status = PaymentRefundStatus.Pending,
            IdempotencyKey = $"test:{orderId}", CreatedAt = DateTime.UtcNow
        };
        db.Add(refund);
        await db.SaveChangesAsync();
        return refund.Id;
    }

    private static IPaymentRefundService Refunds(IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();

    [Fact]
    public async Task Customer_gives_a_bank_account_for_a_cod_refund_and_cannot_redirect_a_gateway_refund()
    {
        await using var app = await CodWorkflowTests.CodAppAsync();
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        var codOrder = (await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()))).OrderId;
        checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutItemAsync(2, new CheckoutItemDto { Quantity = 1 }));
        await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().ChangePaymentMethodAsync(checkout.CheckoutSessionId, 2));
        var vnPayOrder = (await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()))).OrderId;
        var codRefund = await RefundAsync(app, codOrder);
        var vnPayRefund = await RefundAsync(app, vnPayOrder);

        var listed = Assert.Single(await app.RunAsync(sp => Refunds(sp).GetForMyOrderAsync(codOrder)));
        Assert.Equal((true, (string?)null), (listed.NeedsBankAccount, listed.RecipientMasked));
        Assert.False(Assert.Single(await app.RunAsync(sp => Refunds(sp).GetForMyOrderAsync(vnPayOrder))).NeedsBankAccount);

        var recipient = RefundRecipientRules.Normalize("Vietcombank", "0123 456 789", "NGUYEN VAN AN");
        var saved = await app.RunAsync(sp => Refunds(sp).SetMyRecipientAsync(codOrder, codRefund, recipient));
        Assert.Equal((false, "Vietcombank ****6789"), (saved.NeedsBankAccount, saved.RecipientMasked));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Refunds(sp).SetMyRecipientAsync(vnPayOrder, vnPayRefund, recipient)));

        // Khách khác không sửa được khoản hoàn của người khác
        app.ActAs(2, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Refunds(sp).SetMyRecipientAsync(codOrder, codRefund, recipient)));

        // Admin nhập lại tài khoản (khách báo qua điện thoại); có lịch sử
        app.ActAs(1, "Admin");
        var byAdmin = await app.RunAsync(sp => Refunds(sp).SetRecipientByAdminAsync(codRefund, RefundRecipientRules.Normalize("ACB", "99887766", "NGUYEN VAN AN")));
        Assert.Equal("99887766", byAdmin.RecipientAccountNumber);
        Assert.Equal(2, (await app.RunAsync(sp => Refunds(sp).GetEventsAsync(codRefund))).Count(x => x.Note!.StartsWith("Tài khoản nhận hoàn")));
    }

    [Fact]
    public void Bank_account_is_needed_only_for_refunds_without_gateway_or_cash()
    {
        Assert.True(RefundRecipientRules.NeedsBankAccount(false, false, PaymentRefundStatus.Pending, false));
        Assert.False(RefundRecipientRules.NeedsBankAccount(true, false, PaymentRefundStatus.Pending, false));
        Assert.False(RefundRecipientRules.NeedsBankAccount(false, true, PaymentRefundStatus.Pending, false));
        Assert.False(RefundRecipientRules.NeedsBankAccount(false, false, PaymentRefundStatus.Completed, false));
        Assert.False(RefundRecipientRules.NeedsBankAccount(false, false, PaymentRefundStatus.Approved, true));
        Assert.Equal("ACB ****7766", RefundRecipientRules.Masked("ACB", "99887766"));
    }
}
