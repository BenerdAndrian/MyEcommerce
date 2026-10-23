using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Ghi chú của khách (s15r, OrderNoteRules): nhập ở checkout (cả đơn + từng dòng), giữ qua tính lại session, lưu lên đơn khi đặt,
// khách sửa được khi đơn còn chờ xác nhận (đơn người khác 404, sau xác nhận 400), Admin/kho xem ở chi tiết đóng gói.
public class CustomerNoteWorkflowTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;
    private const int WarehouseId = 1;

    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();
    private static IOrderService Orders(IServiceProvider sp) => sp.GetRequiredService<IOrderService>();

    private static async Task<(AppHarness App, CheckoutResultDto Checkout)> CheckoutAsync()
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());
        return (app, checkout);
    }

    [Fact]
    public async Task Notes_go_from_checkout_to_order_to_packing_and_lock_after_confirmation()
    {
        var (app, checkout) = await CheckoutAsync();
        await using var _d = app;
        var sessionId = checkout.CheckoutSessionId;
        var variantId = checkout.CheckoutItems.First().ProductVariantId;

        var result = await app.RunAsync(sp => Checkout(sp).SetCustomerNoteAsync(sessionId, "  Giao giờ hành chính\r\nGọi trước  "));
        Assert.Equal("Giao giờ hành chính\nGọi trước", result.CustomerNote);
        await app.RunAsync(sp => Checkout(sp).SetItemNoteAsync(sessionId, variantId, "Gói kỹ giúp"));

        // Tính lại session (báo giá lại bảo hiểm) không làm mất ghi chú
        result = await app.RunAsync(sp => Checkout(sp).ChangeShippingInsuranceAsync(sessionId, true));
        Assert.Equal("Gói kỹ giúp", result.CheckoutItems.Single(x => x.ProductVariantId == variantId).CustomerNote);
        Assert.Equal("Giao giờ hành chính\nGọi trước", (await app.RunAsync(sp => Checkout(sp).GetCheckoutAsync(sessionId))).CustomerNote);

        var placed = await app.RunAsync(sp => Orders(sp).PlaceOrderAsync(sessionId.ToString()));
        var orderId = placed.OrderId;

        await using (var db = app.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().Include(x => x.OrderItems).SingleAsync(x => x.Id == orderId);
            Assert.Equal("Giao giờ hành chính\nGọi trước", order.CustomerNote);
            Assert.Equal("Gói kỹ giúp", order.OrderItems.Single(x => x.ProductVariantID == variantId && !x.IsGift).CustomerNote);
            Assert.All(order.OrderItems.Where(x => x.ProductVariantID != variantId || x.IsGift), x => Assert.Null(x.CustomerNote));
        }

        var detail = await app.RunAsync(sp => Orders(sp).GetMyOrderDetailAsync(orderId));
        Assert.Equal("Giao giờ hành chính\nGọi trước", detail.CustomerNote);
        var line = detail.OrderItems.Single(x => x.ProductVariantID == variantId && !x.IsGift);
        var otherLine = detail.OrderItems.First(x => x.OrderItemID != line.OrderItemID && !x.IsGift);
        Assert.Equal("Gói kỹ giúp", line.CustomerNote);

        // Khách khác: 404 như đơn không tồn tại
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp =>
            Orders(sp).UpdateMyOrderNotesAsync(orderId, new UpdateOrderNotesRequest { Note = "x" })));

        // Chủ đơn sửa khi còn chờ xác nhận: ghi chú đơn mới, xóa ghi chú dòng 1, thêm ghi chú dòng 2
        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            Orders(sp).UpdateMyOrderNotesAsync(orderId, new UpdateOrderNotesRequest { Note = new string('a', OrderNoteRules.OrderNoteMaxLength + 1) })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            Orders(sp).UpdateMyOrderNotesAsync(orderId, new UpdateOrderNotesRequest { Items = [new() { OrderItemId = 999_999, Note = "x" }] })));

        detail = await app.RunAsync(sp => Orders(sp).UpdateMyOrderNotesAsync(orderId, new UpdateOrderNotesRequest
        {
            Note = "Để ở bảo vệ",
            Items = [new() { OrderItemId = line.OrderItemID, Note = "  " }, new() { OrderItemId = otherLine.OrderItemID, Note = "Màu khác cũng được" }]
        }));
        Assert.Equal("Để ở bảo vệ", detail.CustomerNote);
        Assert.Null(detail.OrderItems.Single(x => x.OrderItemID == line.OrderItemID).CustomerNote);
        Assert.Equal("Màu khác cũng được", detail.OrderItems.Single(x => x.OrderItemID == otherLine.OrderItemID).CustomerNote);

        // Thanh toán + Admin xác nhận → kho thấy ghi chú ở chi tiết đóng gói, khách không sửa được nữa
        await using (var db = app.CreateDbContext())
        {
            var payment = await db.Set<es.Payment>().SingleAsync(x => x.OrderId == orderId && x.AfterSaleId == null);
            payment.PaymentStatus = PaymentStatus.Paid;
            await db.SaveChangesAsync();
        }
        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => Orders(sp).ConfirmOrderAsync(orderId));

        var packing = await app.RunAsync(sp => sp.GetRequiredService<IPackingService>().GetPackingDetailAsync(orderId, WarehouseId, default));
        Assert.Equal("Để ở bảo vệ", packing.CustomerNote);
        Assert.Equal("Màu khác cũng được", packing.AllocatedItems.Single(x => x.OrderItemId == otherLine.OrderItemID).CustomerNote);
        Assert.Null(packing.AllocatedItems.Single(x => x.OrderItemId == line.OrderItemID).CustomerNote);

        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            Orders(sp).UpdateMyOrderNotesAsync(orderId, new UpdateOrderNotesRequest { Note = "Muộn rồi" })));
        Assert.Equal("Để ở bảo vệ", (await app.RunAsync(sp => Orders(sp).GetMyOrderDetailAsync(orderId))).CustomerNote);
    }

    [Fact]
    public async Task Checkout_note_rejects_unknown_line_and_too_long_text()
    {
        var (app, checkout) = await CheckoutAsync();
        await using var _d = app;
        var sessionId = checkout.CheckoutSessionId;
        var variantId = checkout.CheckoutItems.First().ProductVariantId;

        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Checkout(sp).SetItemNoteAsync(sessionId, 999_999, "x")));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            Checkout(sp).SetItemNoteAsync(sessionId, variantId, new string('a', OrderNoteRules.ItemNoteMaxLength + 1))));

        var ok = await app.RunAsync(sp => Checkout(sp).SetItemNoteAsync(sessionId, variantId, new string('a', OrderNoteRules.ItemNoteMaxLength)));
        Assert.Equal(OrderNoteRules.ItemNoteMaxLength, ok.CheckoutItems.Single(x => x.ProductVariantId == variantId).CustomerNote!.Length);

        // Session của người khác: không đọc được (key Redis theo user)
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Checkout(sp).SetCustomerNoteAsync(sessionId, "x")));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   \r\n ", null)]
    [InlineData(" a\r\nb\rc ", "a\nb\nc")]
    public void Normalize_trims_and_unifies_newlines(string? input, string? expected) =>
        Assert.Equal(expected, OrderNoteRules.NormalizeOrderNote(input));

    [Fact]
    public void Normalize_rejects_control_characters_and_counts_length_after_trim()
    {
        Assert.Throws<BadRequestException>(() => OrderNoteRules.NormalizeItemNote("a\u0007b"));
        Assert.Throws<BadRequestException>(() => OrderNoteRules.NormalizeItemNote("a\tb"));
        Assert.Equal(OrderNoteRules.ItemNoteMaxLength,
            OrderNoteRules.NormalizeItemNote("  " + new string('x', OrderNoteRules.ItemNoteMaxLength) + "  ")!.Length);
        Assert.True(OrderNoteRules.CanEdit(OrderFulfillmentStatus.PendingConfirmation));
        Assert.False(OrderNoteRules.CanEdit(OrderFulfillmentStatus.Confirmed));
    }
}
