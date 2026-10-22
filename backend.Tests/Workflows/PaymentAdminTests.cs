using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15m: màn admin thanh toán. Lỗi đã sửa: bật/tắt phương thức không lưu (thiếu SaveChanges), danh sách payment và
// giao dịch không Include → paymentMethodName / orderId rỗng, GET {paymentId}/transactions bỏ kết quả và trả 200 rỗng.
public class PaymentAdminTests
{
    private static IPaymentService Payments(IServiceProvider sp) => sp.GetRequiredService<IPaymentService>();

    private static async Task<es.Payment> OrderPaymentAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        return await db.Payments.AsNoTracking().Include(x => x.PaymentMethods).SingleAsync(x => x.OrderId == orderId && x.AfterSaleId == null);
    }

    private static async Task<bool> IsActiveAsync(AppHarness app, int paymentMethodId)
    {
        await using var db = app.CreateDbContext();
        return (await db.PaymentMethods.AsNoTracking().SingleAsync(x => x.Id == paymentMethodId)).isActive;
    }

    [Fact]
    public async Task Payment_list_and_transactions_carry_order_and_method_details()
    {
        var (app, orderId, _) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        await using var _d = app;
        var payment = await OrderPaymentAsync(app, orderId);

        var row = Assert.Single(await app.RunAsync(sp => Payments(sp).GetPaymentsAsync()), x => x.PaymentId == payment.Id);
        Assert.Equal(orderId, row.OrderId);
        Assert.Equal(payment.PaymentMethods.PaymentName, row.PaymentMethodName);
        Assert.Equal(PaymentStatus.Paid, row.PaymentStatus);

        // Qua controller: trả đúng danh sách giao dịch (trước đây Ok() rỗng)
        var result = await app.RunAsync(sp => new PaymentController(Payments(sp)).GetPaymentTransactions(payment.Id));
        var transactions = Assert.IsType<List<PaymentTransactionResultDto>>(Assert.IsType<OkObjectResult>(result).Value);
        var transaction = Assert.Single(transactions);
        Assert.Equal(orderId, transaction.OrderId);
        Assert.Equal(payment.PaymentMethodId, transaction.PaymentMethodId);
        Assert.Equal(payment.PaymentMethods.PaymentName, transaction.PaymentMethodName);
        Assert.Equal(PaymentStatus.Paid, transaction.PaymentStatus);

        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Payments(sp).GetAllPaymentTransactionByPaymentId(999999)));
    }

    [Fact]
    public async Task Deactivating_a_payment_method_is_saved_and_checkout_validation_refuses_it()
    {
        var (app, orderId, _) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        await using var _d = app;
        var methodId = (await OrderPaymentAsync(app, orderId)).PaymentMethodId;
        Assert.True(await IsActiveAsync(app, methodId));

        await app.RunAsync(sp => Payments(sp).SwitchPaymentMethodStatusDeActive(methodId));
        Assert.False(await IsActiveAsync(app, methodId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Payments(sp).ValidatePaymentMethodAsync(methodId)));

        await app.RunAsync(sp => Payments(sp).SwitchPaymentMethodStatusActive(methodId));
        Assert.True(await IsActiveAsync(app, methodId));
        Assert.Equal(methodId, (await app.RunAsync(sp => Payments(sp).ValidatePaymentMethodAsync(methodId))).Id);

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Payments(sp).SwitchPaymentMethodStatusActive(methodId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Payments(sp).SwitchPaymentMethodStatusActive(999999)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Payments(sp).SwitchPaymentMethodStatusDeActive(999999)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Payments(sp).ValidatePaymentMethodAsync(999999)));
    }
}
