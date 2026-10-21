using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Thanh toán đối tác P3a (user: không tích hợp thanh toán, chỉ ghi nhận cọc / một phần / tất toán): trạng thái thanh toán,
// công nợ phải trả theo hàng đã nhận, hoàn lại từ đối tác, hủy khoản ghi nhầm, kho không thấy tiền.
public class PartnerPaymentWorkflowTests
{
    private static IPurchaseOrderService Orders(IServiceProvider sp) => sp.GetRequiredService<IPurchaseOrderService>();

    // PO: 10 × 100.000, VAT 10 %, chi phí khác 20.000 → tổng 1.120.000
    private static async Task<(AppHarness App, PurchaseOrderDto Po, int PartnerId)> IssuedPoAsync()
    {
        var app = new AppHarness();
        app.ActAs(1, "Admin");
        var partner = await app.RunAsync(sp => sp.GetRequiredService<IPartnerService>().CreateAsync(new PartnerUpsertDto { Code = "PAY", Name = "NCC thanh toán", PartnerType = PartnerType.Supplier }));
        var po = await app.RunAsync(sp => Orders(sp).CreateAsync(new PurchaseOrderUpsertDto
        {
            PartnerId = partner.PartnerId, WarehouseId = 1, OtherCosts = 20_000,
            Lines = [new() { ProductVariantId = 1, OrderedQty = 10, UnitPrice = 100_000, TaxRate = 10 }]
        }));
        Assert.Equal(1_120_000m, po.GrandTotal);
        return (app, po, partner.PartnerId);
    }

    [Fact]
    public void Payment_summary_rule()
    {
        var po = new PurchaseOrder { Currency = "VND", Status = PurchaseOrderStatus.PartiallyReceived, OtherCosts = 20_000, GrandTotal = 1_120_000 };
        po.Lines.Add(new PurchaseOrderLine { OrderedQty = 10, ReceivedQty = 4, UnitPrice = 100_000, TaxRate = 10 });

        var none = PurchaseOrderRules.Payments(po, []);
        Assert.Equal((0m, 460_000m, 1_120_000m, 460_000m, PartnerPaymentState.Unpaid), (none.AmountPaid, none.ReceivedValue, none.AmountDue, none.PayableBalance, none.State));

        var paid = PurchaseOrderRules.Payments(po, [new() { Kind = PartnerPaymentKind.Deposit, Amount = 300_000 }, new() { Kind = PartnerPaymentKind.Partial, Amount = 900_000 },
            new() { Kind = PartnerPaymentKind.Refund, Amount = 80_000 }, new() { Kind = PartnerPaymentKind.Partial, Amount = 999, VoidedAt = DateTime.UtcNow }]);
        Assert.Equal((1_120_000m, PartnerPaymentState.Paid, -660_000m), (paid.AmountPaid, paid.State, paid.PayableBalance));   // trả trước hàng chưa về

        po.Status = PurchaseOrderStatus.ClosedShort;   // đóng thiếu: chỉ phải trả hàng đã nhận
        var closed = PurchaseOrderRules.Payments(po, [new() { Kind = PartnerPaymentKind.Final, Amount = 500_000 }]);
        Assert.Equal((460_000m, PartnerPaymentState.Overpaid, -40_000m), (closed.AmountDue, closed.State, closed.PayableBalance));
    }

    [Fact]
    public async Task Payments_are_recorded_voided_and_summarised_per_partner()
    {
        var (app, po, partnerId) = await IssuedPoAsync();
        await using var _ = app;

        // Nháp chưa ghi nhận được
        var draft = await app.RunAsync(sp => Orders(sp).CreateAsync(new PurchaseOrderUpsertDto
            { PartnerId = partnerId, WarehouseId = 1, Lines = [new() { ProductVariantId = 3, OrderedQty = 1, UnitPrice = 1 }] }));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).RecordPaymentAsync(draft.PurchaseOrderId, new PartnerPaymentInputDto { Amount = 1 })));

        await app.RunAsync(sp => Orders(sp).IssueAsync(po.PurchaseOrderId));
        var deposit = await app.RunAsync(sp => Orders(sp).RecordPaymentAsync(po.PurchaseOrderId, new PartnerPaymentInputDto
            { Kind = PartnerPaymentKind.Deposit, Amount = 336_000, Method = "Chuyển khoản", Reference = "FT123" }));
        Assert.Equal((PartnerPaymentState.DepositPaid, 336_000m), (deposit.PaymentState!.Value, deposit.AmountPaid!.Value));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).RecordPaymentAsync(po.PurchaseOrderId, new PartnerPaymentInputDto { Amount = 0 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).RecordPaymentAsync(po.PurchaseOrderId,
            new PartnerPaymentInputDto { Amount = 1, PaidAt = DateTime.UtcNow.AddDays(2) })));

        // Nhận 10 → công nợ = 1.120.000 − 336.000; ghi nhầm 1 khoản rồi hủy
        var line = po.Lines.Single().LineId;
        await app.RunAsync(sp => Orders(sp).CreateReceiptAsync(po.PurchaseOrderId, new CreateGoodsReceiptDto { Lines = [new() { PurchaseOrderLineId = line, DeliveredQty = 10 }] }));
        var wrong = await app.RunAsync(sp => Orders(sp).RecordPaymentAsync(po.PurchaseOrderId, new PartnerPaymentInputDto { Amount = 7_000_000, Note = "nhập nhầm" }));
        Assert.Equal(PartnerPaymentState.Overpaid, wrong.PaymentState);
        var wrongId = wrong.Payments.Single(x => x.Amount == 7_000_000).PaymentId;
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).VoidPaymentAsync(wrongId, " ")));
        var voided = await app.RunAsync(sp => Orders(sp).VoidPaymentAsync(wrongId, "Nhập nhầm số tiền"));
        Assert.Equal((784_000m, PartnerPaymentState.PartiallyPaid), (voided.PayableBalance!.Value, voided.PaymentState!.Value));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).VoidPaymentAsync(wrongId, "lần 2")));
        await using (var db = app.CreateDbContext())
            Assert.Equal(2, await db.Set<PartnerPayment>().CountAsync(x => x.PurchaseOrderId == po.PurchaseOrderId));   // không xóa

        var final = await app.RunAsync(sp => Orders(sp).RecordPaymentAsync(po.PurchaseOrderId, new PartnerPaymentInputDto { Kind = PartnerPaymentKind.Final, Amount = 784_000 }));
        Assert.Equal((PartnerPaymentState.Paid, 0m), (final.PaymentState!.Value, final.PayableBalance!.Value));

        // Công nợ theo đối tác (PO nháp không tính)
        var payables = await app.RunAsync(sp => Orders(sp).GetPartnerPayablesAsync(partnerId));
        Assert.Equal(0m, payables.TotalPayable);
        Assert.Equal(po.PurchaseOrderId, Assert.Single(payables.PurchaseOrders).PurchaseOrderId);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Orders(sp).GetPartnerPayablesAsync(999999)));

        // PO hủy: chỉ ghi được khoản đối tác hoàn lại
        await app.RunAsync(sp => Orders(sp).IssueAsync(draft.PurchaseOrderId));
        await app.RunAsync(sp => Orders(sp).CancelAsync(draft.PurchaseOrderId, "Đặt nhầm"));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Orders(sp).RecordPaymentAsync(draft.PurchaseOrderId, new PartnerPaymentInputDto { Amount = 1 })));
        await app.RunAsync(sp => Orders(sp).RecordPaymentAsync(draft.PurchaseOrderId, new PartnerPaymentInputDto { Kind = PartnerPaymentKind.Refund, Amount = 1 }));
    }

    [Fact]
    public async Task Warehouse_receivers_never_see_payments()
    {
        var (app, po, _) = await IssuedPoAsync();
        await using var _d = app;
        await app.RunAsync(sp => Orders(sp).IssueAsync(po.PurchaseOrderId));
        await app.RunAsync(sp => Orders(sp).RecordPaymentAsync(po.PurchaseOrderId, new PartnerPaymentInputDto { Amount = 100_000 }));

        await app.ActAsAdminOperatorAsync(1);   // Admin kiêm kho: vẫn thấy (Admin)
        Assert.NotNull((await app.RunAsync(sp => Orders(sp).GetForReceivingAsync(po.PurchaseOrderId))).AmountPaid);

        await using (var db = app.CreateDbContext())
        {
            db.Users.Add(new es.User { Id = 30, UserName = "kho30", Email = "kho30@shop.invalid", HashedPassword = PasswordHashing.DisabledPasswordMarker, RoleID = 4, EmailConfirmedAt = DateTime.UtcNow });
            db.Set<UserWarehouse>().Add(new UserWarehouse { UserId = 30, WarehouseId = 1, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        app.ActAs(30, "Warehouse");
        var staff = await app.RunAsync(sp => Orders(sp).GetForReceivingAsync(po.PurchaseOrderId));
        Assert.Null(staff.AmountPaid);
        Assert.Null(staff.PaymentState);
        Assert.Empty(staff.Payments);
    }
}
