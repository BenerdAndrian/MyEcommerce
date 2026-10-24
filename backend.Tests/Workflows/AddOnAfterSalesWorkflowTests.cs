using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Add-on phase 3 (s15r) + đổi / trả (s15t, business rule 37): phiếu đóng gói hiện add-on + chữ khách nhập; trả hàng chỉ tự
// hoàn tiền hàng, add-on do Admin hoàn từng cái sau kiểm định (AddOnRefundRules); hàng đổi nhận add-on mới tính vào chênh
// lệch; hàng cá nhân hóa không đổi vì đổi ý (D8; lỗi vẫn nhận); tích điểm tính cả add-on đã trả (D6). Đơn thật qua giỏ → VNPay IPN → đóng gói → giao (AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync).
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
    public async Task Packing_list_shows_addons_return_refunds_product_only_and_admin_refunds_addons_after_inspection()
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

        // Trả 1 cái (hàng lỗi)
        d.App.ActAs(CustomerId, "Customer");
        var afterSales = (IServiceProvider sp) => sp.GetRequiredService<IAfterSalesService>();
        var addOnRefunds = (IServiceProvider sp) => sp.GetRequiredService<IAfterSaleAddOnService>();
        var request = await d.App.RunAsync(sp => afterSales(sp).CreateReturnRequestAsync(new ReturnRequestModel
        {
            OrderId = d.OrderId, OrderItemId = line.Id, ProductVariantId = Variant, Quantity = 1,
            Reason = ReturnReason.SpoiledProduct, PickUpAddressId = 1, ImageFiles = []
        }, default));
        await d.App.ActAsAdminOperatorAsync(AdminId);
        await d.App.RunAsync(sp => afterSales(sp).ApproveAfterSalesRequestAsync(request.AfterSaleId, default));
        await d.App.RunAsync(sp => sp.GetRequiredService<IAfterSaleLogisticsService>().PrepareReturnShipmentAsync(request.AfterSaleId, default));
        await d.App.RunAsync(sp => sp.GetRequiredService<IAfterSaleLogisticsService>().ReceiveReturnAsync(request.AfterSaleId, "đã nhận", default));

        // Chưa kiểm định → chưa hoàn add-on được
        var beforeInspection = await d.App.RunAsync(sp => addOnRefunds(sp).GetRefundOptionsAsync(request.AfterSaleId, default));
        Assert.All(beforeInspection, x => Assert.Equal((AddOnRefundRules.NotApprovedMessage, 0m), (x.NotAllowedReason, x.MaxRefundable)));

        await d.App.RunAsync(sp => afterSales(sp).ApproveInspection(request.AfterSaleId, "đạt"));
        await d.App.RunAsync(sp => afterSales(sp).RefundToUser(request.AfterSaleId));

        // Hoàn trả hàng tự động = CHỈ tiền hàng của 1 cái (add-on do Admin quyết định riêng)
        var refunds = (IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();
        var productRefund = (await d.App.RunAsync(sp => refunds(sp).GetAsync(null, 50)))
            .Single(x => x.AfterSaleId == request.AfterSaleId);
        Assert.Equal(OrderItemPricing.ShareForUnits(OrderItemPricing.PaidProductAmount(line), 2, 0, 1, "VND"), productRefund.ProductAmount);

        // Phương án hoàn: trả hàng = lỗi do shop → cả khắc tên (không hoàn khi đổi ý) cũng hoàn được, tối đa phần của 1 cái
        var options = await d.App.RunAsync(sp => addOnRefunds(sp).GetRefundOptionsAsync(request.AfterSaleId, default));
        var engraving = options.Single(x => x.Name == "Khắc tên");
        var card = options.Single(x => x.Name == "Thiệp");
        Assert.Equal((false, 60_000m, 30_000m, (string?)null), (engraving.IsRefundable, engraving.PaidAmount, engraving.MaxRefundable, engraving.NotAllowedReason));
        Assert.Equal((20_000m, 10_000m), (card.PaidAmount, card.MaxRefundable));

        // Thiếu lý do → 400; vượt tối đa → 400
        await Assert.ThrowsAsync<BadRequestException>(() => d.App.RunAsync(sp => addOnRefunds(sp).RefundAsync(request.AfterSaleId,
            new AddOnRefundRequest { Items = [new() { OrderItemAddOnId = card.OrderItemAddOnId }] }, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => d.App.RunAsync(sp => addOnRefunds(sp).RefundAsync(request.AfterSaleId,
            new AddOnRefundRequest { Items = [new() { OrderItemAddOnId = card.OrderItemAddOnId, Amount = 10_001m }], Reason = "lỗi" }, default)));

        // Hoàn thiệp (tối đa) + khắc tên một phần, lý do theo mẫu
        int templateId;
        await using (var db = d.App.CreateDbContext())
        {
            await DefaultReasonTemplates.SeedAsync(db, DateTime.UtcNow);   // như lúc khởi động app
            templateId = (await db.Set<ReasonTemplate>().AsNoTracking().FirstAsync(x => x.Purpose == ReasonPurpose.AddOnRefund)).Id;
        }
        var created = await d.App.RunAsync(sp => addOnRefunds(sp).RefundAsync(request.AfterSaleId, new AddOnRefundRequest
        {
            Items = [new() { OrderItemAddOnId = card.OrderItemAddOnId }, new() { OrderItemAddOnId = engraving.OrderItemAddOnId, Amount = 15_000m }],
            ReasonTemplateId = templateId
        }, default));
        Assert.Equal([10_000m, 15_000m], created.OrderBy(x => x.Amount).Select(x => x.Amount));
        Assert.All(created, x => Assert.Equal(PaymentRefundReason.AfterSaleAddOn, x.Reason));

        // Đã ghi hoàn → phương án trừ đi; gửi lại cùng add-on cho cùng yêu cầu → 409
        var after = await d.App.RunAsync(sp => addOnRefunds(sp).GetRefundOptionsAsync(request.AfterSaleId, default));
        Assert.All(after, x => Assert.Equal((AddOnRefundRules.AlreadyRecordedMessage, 0m), (x.NotAllowedReason, x.MaxRefundable)));
        Assert.Equal(15_000m, after.Single(x => x.Name == "Khắc tên").RefundedAmount);
        await Assert.ThrowsAsync<ConflictException>(() => d.App.RunAsync(sp => addOnRefunds(sp).RefundAsync(request.AfterSaleId,
            new AddOnRefundRequest { Items = [new() { OrderItemAddOnId = card.OrderItemAddOnId }], Reason = "lần 2" }, default)));
    }

    [Fact]
    public async Task Replacement_gets_new_addons_priced_into_the_gap_and_old_addons_stay_on_the_old_line()
    {
        var d = await DeliveredWithAddOnsAsync();
        await using var _d = d.App;
        var line = await LineAsync(d);

        // Đổi vì lỗi sang cùng variant, khách chọn thiệp cho món thay thế (khắc tên cũ không chuyển)
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(d.App, d.OrderId, toVariant: Variant,
            reason: ExchangeReason.SpoiledProduct, toAddOns: [new() { AddOnId = d.CardId }]);

        decimal price;
        await using (var db = d.App.CreateDbContext())
        {
            var exchange = await db.Set<AfterSalesExchangeItem>().AsNoTracking().Include(x => x.AddOns).SingleAsync(x => x.AfterSalesId == afterSaleId);
            var addOn = Assert.Single(exchange.AddOns);
            Assert.Equal((d.CardId, 10_000m, 1), (addOn.AddOnId, addOn.Amount, addOn.ChargeQuantity));
            price = exchange.UnitPriceSnapshot!.Value;
        }

        await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(d.App, afterSaleId);
        await d.App.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveInspection(afterSaleId, "đạt"));

        await using (var db = d.App.CreateDbContext())
        {
            var afterSale = await db.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == afterSaleId);
            var returnedPaid = OrderItemPricing.ShareForUnits(OrderItemPricing.PaidProductAmount(line), 2, 0, 1, "VND");
            Assert.Equal(price + 10_000m - returnedPaid, afterSale.PriceGapAmount);
        }

        // Add-on cũ vẫn ở dòng cũ; đổi vì lỗi → Admin được hoàn cả khắc tên
        var options = await d.App.RunAsync(sp => sp.GetRequiredService<IAfterSaleAddOnService>().GetRefundOptionsAsync(afterSaleId, default));
        Assert.Equal(["Khắc tên", "Thiệp"], options.Select(x => x.Name));
        Assert.All(options, x => Assert.Null(x.NotAllowedReason));
    }

    [Theory]
    [InlineData(AfterSaleType.Return, null, false, true)]
    [InlineData(AfterSaleType.Exchange, ExchangeReason.SpoiledProduct, false, true)]
    [InlineData(AfterSaleType.Exchange, ExchangeReason.ProductMismatch, false, true)]
    [InlineData(AfterSaleType.Exchange, ExchangeReason.MindChange, false, false)]
    [InlineData(AfterSaleType.Exchange, ExchangeReason.MindChange, true, true)]
    public void Addon_refund_rule_allows_non_refundable_addons_only_on_shop_fault(AfterSaleType type, ExchangeReason? reason, bool isRefundable, bool allowed) =>
        Assert.Equal(allowed, AddOnRefundRules.NotAllowedReason(isRefundable, type, reason) == null);

    [Theory]
    [InlineData(20_000, 2, 1, 0, 10_000)]      // phần của 1 / 2 cái
    [InlineData(20_000, 2, 2, 0, 20_000)]      // trả hết → toàn bộ
    [InlineData(20_000, 2, 1, 15_000, 5_000)]  // không vượt phần còn chưa hoàn
    [InlineData(20_000, 2, 1, 20_000, 0)]
    [InlineData(10_000, 3, 1, 0, 3_333)]       // làm tròn VND
    [InlineData(20_000, 0, 1, 0, 0)]
    public void Addon_refund_cap_is_the_units_share_minus_already_refunded(int paid, int lineQuantity, int units, int refunded, int expected) =>
        Assert.Equal(expected, AddOnRefundRules.Cap(paid, lineQuantity, units, refunded, "VND"));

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
