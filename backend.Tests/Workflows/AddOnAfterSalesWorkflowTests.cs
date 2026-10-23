using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Add-on phase 3 (s15r): phiếu đóng gói hiện add-on + chữ khách nhập; trả hàng hoàn kèm add-on hoàn được (D7: không hoàn
// add-on Admin đánh dấu không hoàn, vd khắc); hàng cá nhân hóa không đổi vì đổi ý (D8; lỗi vẫn nhận); tích điểm tính cả
// add-on đã trả (D6). Đơn thật qua giỏ → VNPay IPN → đóng gói → giao (AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync).
public class AddOnAfterSalesWorkflowTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;
    private const int Variant = 1;   // dòng giỏ 1 của khách 3 (2 cái)

    private sealed record Delivered(AppHarness App, int OrderId, int EngravingId, int CardId);

    // Khắc tên (chữ, theo đơn vị, KHÔNG hoàn, cá nhân hóa) + thiệp (theo đơn vị, hoàn được) cho sản phẩm của variant 1
    private static async Task<Delivered> DeliveredWithAddOnsAsync()
    {
        int engravingId = 0, cardId = 0;
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync(beforeCheckout: async app =>
        {
            int productId;
            await using (var db = app.CreateDbContext())
                productId = (await db.Set<ProductVariants>().AsNoTracking().SingleAsync(x => x.Id == Variant)).ProductID;

            await app.ActAsAdminOperatorAsync(AdminId);
            var addOns = (IServiceProvider sp) => sp.GetRequiredService<IProductAddOnService>();
            engravingId = (await app.RunAsync(sp => addOns(sp).CreateAsync(new ProductAddOnUpsertDto
            {
                ProductId = productId, Name = "Khắc tên", Price = 30_000m, InputType = AddOnInputType.Text, MaxTextLength = 20,
                PricingBasis = AddOnPricingBasis.PerUnit, IsRefundable = false, IsPersonalised = true
            }))).AddOnId;
            cardId = (await app.RunAsync(sp => addOns(sp).CreateAsync(new ProductAddOnUpsertDto
            {
                ProductId = productId, Name = "Thiệp", Price = 10_000m, InputType = AddOnInputType.None, PricingBasis = AddOnPricingBasis.PerUnit
            }))).AddOnId;

            app.ActAs(CustomerId, "Customer");
            await app.RunAsync(sp => sp.GetRequiredService<ICartAddOnService>().SetAsync(1,
                [new() { AddOnId = engravingId, Text = "Minh & Lan" }, new() { AddOnId = cardId }]));
        });
        return new Delivered(app, orderId, engravingId, cardId);
    }

    private static async Task<es.OrderItem> LineAsync(Delivered d)
    {
        await using var db = d.App.CreateDbContext();
        return await db.OrderItems.AsNoTracking().Include(x => x.AddOns)
            .SingleAsync(x => x.OrderID == d.OrderId && x.ProductVariantID == Variant && !x.IsGift && !x.IsAddOnMaterial);
    }

    [Fact]
    public async Task Packing_list_shows_addons_and_returns_refund_only_refundable_addons()
    {
        var d = await DeliveredWithAddOnsAsync();
        await using var _d = d.App;
        var line = await LineAsync(d);
        Assert.Equal(2, line.Quantity);

        // Phiếu đóng gói: kho thấy khắc tên kèm chữ khách nhập + thiệp
        await d.App.ActAsAdminOperatorAsync(AdminId);
        var packing = await d.App.RunAsync(sp => sp.GetRequiredService<IPackingService>().GetPackingDetailAsync(d.OrderId, 1, default));
        var packed = packing.AllocatedItems.Single(x => x.OrderItemId == line.Id);
        Assert.Equal(["Khắc tên", "Thiệp"], packed.AddOns.Select(x => x.Name));
        Assert.Equal(("Minh & Lan", true, 2), packed.AddOns.Where(x => x.Name == "Khắc tên").Select(x => (x.Text, x.IsPersonalised, x.ChargeQuantity)).Single());

        // Đổi vì đổi ý: hàng đã khắc → 400
        await Assert.ThrowsAsync<BadRequestException>(() =>
            AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(d.App, d.OrderId, toVariant: Variant, reason: ExchangeReason.MindChange));

        // Trả 1 cái (hàng lỗi): hoàn tiền hàng + thiệp của 1 cái; khắc tên không hoàn
        d.App.ActAs(CustomerId, "Customer");
        var afterSales = (IServiceProvider sp) => sp.GetRequiredService<IAfterSalesService>();
        var request = await d.App.RunAsync(sp => afterSales(sp).CreateReturnRequestAsync(new ReturnRequestModel
        {
            OrderId = d.OrderId, OrderItemId = line.Id, ProductVariantId = Variant, Quantity = 1,
            Reason = ReturnReason.SpoiledProduct, PickUpAddressId = 1, ImageFiles = []
        }, default));
        await d.App.ActAsAdminOperatorAsync(AdminId);
        await d.App.RunAsync(sp => afterSales(sp).ApproveAfterSalesRequestAsync(request.AfterSaleId, default));
        await d.App.RunAsync(sp => sp.GetRequiredService<IAfterSaleLogisticsService>().PrepareReturnShipmentAsync(request.AfterSaleId, default));
        await d.App.RunAsync(sp => sp.GetRequiredService<IAfterSaleLogisticsService>().ReceiveReturnAsync(request.AfterSaleId, "đã nhận", default));
        await d.App.RunAsync(sp => afterSales(sp).ApproveInspection(request.AfterSaleId, "đạt"));
        await d.App.RunAsync(sp => afterSales(sp).RefundToUser(request.AfterSaleId));

        var refund = (await d.App.RunAsync(sp => sp.GetRequiredService<IPaymentRefundService>().GetAsync(null, 50)))
            .Single(x => x.AfterSaleId == request.AfterSaleId);
        var card = line.AddOns.Single(x => x.AddOnId == d.CardId);
        var expected = OrderItemPricing.ShareForUnits(OrderItemPricing.PaidProductAmount(line), 2, 0, 1, "VND")
            + OrderItemPricing.ShareForUnits(OrderItemPricing.PaidAddOnAmount(card), 2, 0, 1, "VND");
        Assert.Equal(expected, refund.ProductAmount);
        Assert.Equal(10_000m, OrderItemPricing.RefundableAddOnsAmount(line) / 2);
    }

    [Fact]
    public async Task Exchange_for_a_defect_is_still_accepted_for_a_personalised_item()
    {
        var d = await DeliveredWithAddOnsAsync();
        await using var _d = d.App;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(d.App, d.OrderId, toVariant: Variant,
            reason: ExchangeReason.SpoiledProduct);
        Assert.True(afterSaleId > 0);
    }

    [Fact]
    public async Task Loyalty_points_count_paid_addons()
    {
        var d = await DeliveredWithAddOnsAsync();
        await using var _d = d.App;
        var line = await LineAsync(d);

        decimal expectedBasis;
        await using (var db = d.App.CreateDbContext())
            expectedBasis = (await db.OrderItems.AsNoTracking().Include(x => x.AddOns).Where(x => x.OrderID == d.OrderId).ToListAsync())
                .Sum(x => OrderItemPricing.PaidProductAmount(x) + OrderItemPricing.PaidAddOnsAmount(x));
        Assert.Equal(80_000m, OrderItemPricing.PaidAddOnsAmount(line));   // (30.000 + 10.000) × 2, không dùng điểm

        d.App.ActAs(CustomerId, "Customer");
        Assert.Equal(OrderFulfillmentStatus.Completed,
            await d.App.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(d.OrderId)));
        await d.App.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

        await using (var db = d.App.CreateDbContext())
        {
            var earn = await db.Set<LoyaltyPointEntry>().AsNoTracking().SingleAsync(x => x.OrderId == d.OrderId && x.Kind == LoyaltyEntryKind.Earn);
            Assert.Equal(expectedBasis, earn.BasisAmount);
        }
    }

    [Fact]
    public void Change_of_mind_rule_only_blocks_personalised_lines()
    {
        var plain = new es.OrderItem();
        plain.AddOns.Add(new OrderItemAddOn { IsPersonalised = false });
        OrderItemLifecycleRules.EnsureChangeOfMindAllowed(plain);

        var engraved = new es.OrderItem();
        engraved.AddOns.Add(new OrderItemAddOn { IsPersonalised = true });
        Assert.Throws<BadRequestException>(() => OrderItemLifecycleRules.EnsureChangeOfMindAllowed(engraved));
    }
}
