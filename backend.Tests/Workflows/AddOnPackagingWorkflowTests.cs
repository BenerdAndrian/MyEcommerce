using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Đóng gói theo add-on (user 2026-10-23, thay D10): hộp quà premium (THAY quy cách, theo đơn vị) + thiệp (CỘNG cân nặng, theo dòng,
// có vật tư) → báo giá carrier ở checkout, đặt hàng, tính lại kiện khi đóng gói đều theo cùng quy cách; bản ghi đè theo variant
// thay thông số chung; dòng vật tư không cộng thêm lần nữa vào kiện. Không add-on đóng gói → quy cách thường.
public class AddOnPackagingWorkflowTests
{
    private const int Quantity = 2;
    private const decimal BoxWeight = 500m;
    private const decimal CardWeight = 20m;

    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();
    private static IProductAddOnService AddOns(IServiceProvider sp) => sp.GetRequiredService<IProductAddOnService>();

    private sealed record Packaged(AddOnCheckoutWorkflowTests.Setup S, int BoxId, int CardId, int CardChoiceId);

    private static async Task<Packaged> SetupAsync()
    {
        var s = await AddOnCheckoutWorkflowTests.SetupAsync(materialStock: 10);
        await s.App.ActAsAdminOperatorAsync(1);
        var box = await s.App.RunAsync(sp => AddOns(sp).CreateAsync(new ProductAddOnUpsertDto
        {
            ProductId = s.ProductId, Name = "Hộp quà premium", Price = 50_000m, InputType = AddOnInputType.None,
            PricingBasis = AddOnPricingBasis.PerUnit, PackagingEffect = AddOnPackagingEffect.Replace,
            PackagingWeight = BoxWeight, PackagingLength = 45m, PackagingWidth = 35m, PackagingHeight = 25m
        }));
        var card = await s.App.RunAsync(sp => AddOns(sp).CreateAsync(new ProductAddOnUpsertDto
        {
            ProductId = s.ProductId, Name = "Thiệp", InputType = AddOnInputType.Choice, PricingBasis = AddOnPricingBasis.PerLine,
            MaterialVariantId = s.MaterialVariantId, MaterialQuantity = 1,
            PackagingEffect = AddOnPackagingEffect.Add, PackagingWeight = CardWeight,
            Choices = [new() { Label = "Thiệp sinh nhật", Price = 10_000m }]
        }));
        s.App.ActAs(3, "Customer");
        return new Packaged(s, box.AddOnId, card.AddOnId, card.Choices[0].ChoiceId);
    }

    private static List<AddOnSelectionInput> BoxAndCard(Packaged p) =>
        [new() { AddOnId = p.BoxId }, new() { AddOnId = p.CardId, ChoiceId = p.CardChoiceId }];

    // Cân nặng cả kiện mà carrier được hỏi giá ở lần báo giá gần nhất (1 dòng hàng → mọi request cùng tổng)
    private static decimal LastQuotedWeight(AppHarness app) =>
        app.Carrier.RateRequests.Last().ParcelSpec.Sum(x => x.TotalWeight);

    [Fact]
    public async Task Checkout_placement_and_packing_use_the_addon_packaging()
    {
        var p = await SetupAsync();
        var app = p.S.App;
        await using var _d = app;

        // Không add-on đóng gói: quy cách thường
        var plain = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(p.S.VariantId, new CheckoutItemDto { Quantity = Quantity }));
        var normalWeight = LastQuotedWeight(app);

        // Hộp (thay: hàng + 500 g mỗi cái, kích thước hộp) + thiệp (cộng 20 g cho cả dòng)
        var requestsBefore = app.Carrier.RateRequests.Count;
        var boxed = await app.RunAsync(sp => Checkout(sp).SetItemAddOnsAsync(plain.CheckoutSessionId, p.S.VariantId, BoxAndCard(p)));
        Assert.True(app.Carrier.RateRequests.Count > requestsBefore, "đổi add-on đóng gói phải báo giá ship lại");
        var expected = normalWeight + BoxWeight * Quantity + CardWeight;
        Assert.Equal(expected, LastQuotedWeight(app));
        Assert.Equal(45m, app.Carrier.RateRequests.Last().ParcelSpec.Max(x => x.Length));
        Assert.Equal(CheckoutPricing.CalculateOrderTotal(boxed.TotalOrderSubtotal, boxed.DiscountOnTotal, boxed.AddOnAmount,
            boxed.LoyaltyDiscountAmount, boxed.TotalShippingFee, boxed.DiscountShippingFee, "VND"), boxed.TotalPromotionAppliedOrderPrice);

        // Bỏ add-on không đổi đóng gói (giữ hộp + thiệp) → không báo giá lại; bỏ hộp → về thường + thiệp
        requestsBefore = app.Carrier.RateRequests.Count;
        await app.RunAsync(sp => Checkout(sp).SetItemAddOnsAsync(plain.CheckoutSessionId, p.S.VariantId, BoxAndCard(p)));
        Assert.Equal(requestsBefore, app.Carrier.RateRequests.Count);
        await app.RunAsync(sp => Checkout(sp).SetItemAddOnsAsync(plain.CheckoutSessionId, p.S.VariantId,
            [new() { AddOnId = p.CardId, ChoiceId = p.CardChoiceId }]));
        Assert.Equal(normalWeight + CardWeight, LastQuotedWeight(app));
        boxed = await app.RunAsync(sp => Checkout(sp).SetItemAddOnsAsync(plain.CheckoutSessionId, p.S.VariantId, BoxAndCard(p)));

        // Đặt hàng: lập lại phương án cùng quy cách → phí khớp phiên
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(plain.CheckoutSessionId.ToString()));
        Assert.Equal(expected, LastQuotedWeight(app));
        Assert.Equal(boxed.TotalPromotionAppliedOrderPrice, placed.TotalAmount);

        // Đóng gói: tính lại kiện theo add-on của dòng; dòng vật tư (giấy thiệp) không cộng thêm
        await using (var db = app.CreateDbContext())
        {
            var payment = await db.Set<es.Payment>().SingleAsync(x => x.OrderId == placed.OrderId && x.AfterSaleId == null);
            payment.PaymentStatus = PaymentStatus.Paid;
            await db.SaveChangesAsync();
        }
        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ConfirmOrderAsync(placed.OrderId));
        var packing = sp_Packing(app);
        var shipmentId = (await app.RunAsync(sp => packing(sp).GetShipmentsAsync(placed.OrderId, 1, default))).Single().ShipmentId;
        var shipment = await app.RunAsync(sp => packing(sp).GetShipmentAsync(shipmentId, default));
        var parcelId = shipment.Parcels.Single().ParcelId;
        var parcelItems = await app.RunAsync(sp => packing(sp).GetParcelItemsAsync(shipmentId, parcelId, default));
        await app.RunAsync(sp => packing(sp).UpdateParcelAsync(shipmentId, parcelId, new UpdateParcelRequest
        {
            UpdateParcelItem = parcelItems.Select(x => new UpdateParcelItem { ProductVariantId = x.ProductVariantId, Quantity = x.Quantity }).ToList()
        }, default));

        await using (var db = app.CreateDbContext())
        {
            var parcel = await db.Set<Parcel>().AsNoTracking().SingleAsync(x => x.Id == parcelId);
            Assert.NotEqual(ParcelEstimateStatus.MissingPackagingSpec, parcel.ParcelEstimationStatus);
            Assert.Equal(expected, parcel.ParcelWeight);
            Assert.Equal(45m, parcel.ParcelLength);
        }
    }

    [Fact]
    public async Task Variant_override_replaces_the_addon_defaults_and_targets_are_checked()
    {
        var p = await SetupAsync();
        var app = p.S.App;
        await using var _d = app;
        IAddOnPackagingOverrideService Overrides(IServiceProvider sp) => sp.GetRequiredService<IAddOnPackagingOverrideService>();

        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => Overrides(sp).SetAsync(p.BoxId, null, p.S.VariantId,
            new AddOnPackagingOverrideInput { Weight = 900m, Length = 50m, Width = 40m, Height = 30m }));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Overrides(sp).SetAsync(p.BoxId, null, p.S.VariantId,
            new AddOnPackagingOverrideInput { Weight = 0m, Length = 50m, Width = 40m, Height = 30m })));
        int otherProductVariant;
        await using (var db = app.CreateDbContext())
            otherProductVariant = await db.Set<ProductVariants>().Where(x => x.ProductID != p.S.ProductId).Select(x => x.Id).FirstAsync();
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Overrides(sp).SetAsync(p.BoxId, null, otherProductVariant,
            new AddOnPackagingOverrideInput { Weight = 1m, Length = 1m, Width = 1m, Height = 1m })));   // add-on không áp cho sản phẩm đó
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Overrides(sp).SetAsync(p.S.EngravingId, p.S.ProductId, null,
            new AddOnPackagingOverrideInput { Weight = 1m, Length = 1m, Width = 1m, Height = 1m })));   // add-on không đổi đóng gói
        // Sửa lần 2 = cập nhật cùng bản ghi
        await app.RunAsync(sp => Overrides(sp).SetAsync(p.BoxId, null, p.S.VariantId,
            new AddOnPackagingOverrideInput { Weight = 950m, Length = 50m, Width = 40m, Height = 30m }));
        Assert.Single(await app.RunAsync(sp => Overrides(sp).GetAsync(p.BoxId)));

        app.ActAs(3, "Customer");
        await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(p.S.VariantId,
            new CheckoutItemDto { Quantity = Quantity, AddOns = [new() { AddOnId = p.BoxId }] }));
        Assert.Equal(950m * Quantity, LastQuotedWeight(app));
        Assert.Equal(50m, app.Carrier.RateRequests.Last().ParcelSpec.Max(x => x.Length));

        // Xóa bản ghi đè → về thông số chung của add-on
        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => Overrides(sp).DeleteAsync(p.BoxId, null, p.S.VariantId));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Overrides(sp).DeleteAsync(p.BoxId, null, p.S.VariantId)));
    }

    [Fact]
    public async Task Definitions_and_selections_are_validated()
    {
        var p = await SetupAsync();
        var app = p.S.App;
        await using var _d = app;

        // Hai hộp (thay quy cách) trên một dòng → 400
        await app.ActAsAdminOperatorAsync(1);
        var box2 = await app.RunAsync(sp => AddOns(sp).CreateAsync(new ProductAddOnUpsertDto
        {
            ProductId = p.S.ProductId, Name = "Hộp gỗ", InputType = AddOnInputType.None, PricingBasis = AddOnPricingBasis.PerUnit,
            PackagingEffect = AddOnPackagingEffect.Replace, PackagingWeight = 300m, PackagingLength = 30m, PackagingWidth = 20m, PackagingHeight = 10m
        }));
        foreach (var bad in new[]
        {
            // Thay quy cách phải theo đơn vị, cần kích thước hộp; cộng thêm theo dòng không cộng kích thước; cộng thêm cần giá trị
            new ProductAddOnUpsertDto { ProductId = p.S.ProductId, Name = "x", PricingBasis = AddOnPricingBasis.PerLine,
                PackagingEffect = AddOnPackagingEffect.Replace, PackagingLength = 1, PackagingWidth = 1, PackagingHeight = 1 },
            new ProductAddOnUpsertDto { ProductId = p.S.ProductId, Name = "x", PackagingEffect = AddOnPackagingEffect.Replace, PackagingWeight = 10 },
            new ProductAddOnUpsertDto { ProductId = p.S.ProductId, Name = "x", PricingBasis = AddOnPricingBasis.PerLine,
                PackagingEffect = AddOnPackagingEffect.Add, PackagingLength = 2 },
            new ProductAddOnUpsertDto { ProductId = p.S.ProductId, Name = "x", PackagingEffect = AddOnPackagingEffect.Add },
            new ProductAddOnUpsertDto { ProductId = p.S.ProductId, Name = "x", PackagingEffect = AddOnPackagingEffect.Add, PackagingWeight = -1 },
            new ProductAddOnUpsertDto { ProductId = p.S.ProductId, Name = "x", PackagingEffect = (AddOnPackagingEffect)9 },
        })
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => AddOns(sp).CreateAsync(bad)));

        app.ActAs(3, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(p.S.VariantId,
            new CheckoutItemDto { Quantity = 1, AddOns = [new() { AddOnId = p.BoxId }, new() { AddOnId = box2.AddOnId }] })));
    }

    // s15r (user 2026-10-23): hộp premium tối đa 4 cái / kiện → 10 cái = kiện 4 + 4 + 2, chỉ chứa hàng đóng hộp
    [Fact]
    public async Task Boxed_units_go_in_parcels_of_at_most_the_addon_limit()
    {
        var p = await SetupAsync();
        var app = p.S.App;
        await using var _d = app;
        await using (var db = app.CreateDbContext())
        {
            foreach (var stock in await db.Set<es.Stock>().Where(x => x.ProductVariantID == p.S.VariantId).ToListAsync())
                (stock.OnHand, stock.ReservedQuantity) = (stock.WarehouseID == 1 ? 100 : 0, 0);
            await db.SaveChangesAsync();
        }

        await app.ActAsAdminOperatorAsync(1);
        var small = await app.RunAsync(sp => AddOns(sp).CreateAsync(new ProductAddOnUpsertDto
        {
            ProductId = p.S.ProductId, Name = "Hộp nhỏ", InputType = AddOnInputType.None, PricingBasis = AddOnPricingBasis.PerUnit,
            PackagingEffect = AddOnPackagingEffect.Replace, PackagingWeight = 100m, PackagingLength = 20m, PackagingWidth = 15m,
            PackagingHeight = 5m, MaxUnitsPerParcel = 4
        }));
        Assert.Equal(4, small.MaxUnitsPerParcel);

        app.ActAs(3, "Customer");
        await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(p.S.VariantId,
            new CheckoutItemDto { Quantity = 10, AddOns = [new() { AddOnId = small.AddOnId }] }));
        var parcels = app.Carrier.RateRequests.Last().ParcelSpec;
        var unitWeight = parcels.Max(x => x.TotalWeight) / 4;
        Assert.Equal([4m, 4m, 2m], parcels.Select(x => x.TotalWeight / unitWeight).OrderByDescending(x => x).ToList());
        Assert.All(parcels, x => Assert.Equal(20m, x.Length));
    }

    [Fact]
    public void Resolve_rules()
    {
        var normal = new PackagingSpec { Id = 7, ProductVariantId = 3, Weight = 200m, Length = 20m, Width = 10m, Height = 5m, Quantity = 1 };
        AddOnPackagingRules.Selected Sel(AddOnPackagingEffect e, AddOnPricingBasis b, decimal w, decimal l = 0, decimal wi = 0, decimal h = 0,
            AddOnPackagingOverride? o = null) => new(1, e, b, w, l, wi, h, o);

        Assert.Same(normal, AddOnPackagingRules.Resolve(normal, 2, []));
        Assert.Same(normal, AddOnPackagingRules.Resolve(normal, 2, [Sel(AddOnPackagingEffect.None, AddOnPricingBasis.PerUnit, 99)]));

        var replaced = AddOnPackagingRules.Resolve(normal, 2, [Sel(AddOnPackagingEffect.Replace, AddOnPricingBasis.PerUnit, 500, 45, 35, 25)])!;
        Assert.Equal((700m, 45m, 35m, 25m, 7), (replaced.Weight, replaced.Length, replaced.Width, replaced.Height, replaced.Id));

        var overridden = AddOnPackagingRules.Resolve(normal, 2, [Sel(AddOnPackagingEffect.Replace, AddOnPricingBasis.PerUnit, 500, 45, 35, 25,
            new AddOnPackagingOverride { Weight = 900, Length = 50, Width = 40, Height = 30 })])!;
        Assert.Equal((900m, 50m, 40m, 30m), (overridden.Weight, overridden.Length, overridden.Width, overridden.Height));

        var addUnit = AddOnPackagingRules.Resolve(normal, 2, [Sel(AddOnPackagingEffect.Add, AddOnPricingBasis.PerUnit, 30, 1, 1, 2)])!;
        Assert.Equal((230m, 21m, 11m, 7m), (addUnit.Weight, addUnit.Length, addUnit.Width, addUnit.Height));
        var addLine = AddOnPackagingRules.Resolve(normal, 4, [Sel(AddOnPackagingEffect.Add, AddOnPricingBasis.PerLine, 20)])!;
        Assert.Equal((205m, 20m), (addLine.Weight, addLine.Length));
        // Ghi đè của add-on cộng thêm = quy cách đầy đủ → cộng phần chênh so với thường, cũng áp lên hộp
        var both = AddOnPackagingRules.Resolve(normal, 1,
        [
            Sel(AddOnPackagingEffect.Replace, AddOnPricingBasis.PerUnit, 500, 45, 35, 25),
            Sel(AddOnPackagingEffect.Add, AddOnPricingBasis.PerUnit, 0, o: new AddOnPackagingOverride { Weight = 260, Length = 20, Width = 12, Height = 5 })
        ])!;
        Assert.Equal((760m, 45m, 37m, 25m), (both.Weight, both.Length, both.Width, both.Height));

        Assert.Null(AddOnPackagingRules.Resolve(null, 1, [Sel(AddOnPackagingEffect.Add, AddOnPricingBasis.PerUnit, 10)]));
        Assert.NotNull(AddOnPackagingRules.Resolve(null, 1, [Sel(AddOnPackagingEffect.Replace, AddOnPricingBasis.PerUnit, 0, 1, 1, 1,
            new AddOnPackagingOverride { Weight = 1, Length = 1, Width = 1, Height = 1 })]));

        Assert.NotNull(AddOnPackagingRules.ValidateSelection([AddOnPackagingEffect.Replace, AddOnPackagingEffect.Replace]));

        // Giới hạn cái / kiện: chỉ cho Thay thế, ≥ 1; spec đã tính mang theo giới hạn; chia đầy trước
        Assert.Equal(4, AddOnPackagingRules.Resolve(normal, 10, [new(1, AddOnPackagingEffect.Replace, AddOnPricingBasis.PerUnit, 1, 2, 2, 2, null, 4)])!.MaxUnitsPerParcel);
        Assert.Null(AddOnPackagingRules.ValidateDefinition(AddOnPackagingEffect.Replace, AddOnPricingBasis.PerUnit, 1, 2, 2, 2, 4));
        Assert.NotNull(AddOnPackagingRules.ValidateDefinition(AddOnPackagingEffect.Replace, AddOnPricingBasis.PerUnit, 1, 2, 2, 2, 0));
        Assert.NotNull(AddOnPackagingRules.ValidateDefinition(AddOnPackagingEffect.Add, AddOnPricingBasis.PerUnit, 1, 0, 0, 0, 4));
        Assert.Equal([4, 4, 2], AddOnPackagingRules.ChunkQuantity(10, 4));
        Assert.Equal([3], AddOnPackagingRules.ChunkQuantity(3, 4));
        Assert.Empty(AddOnPackagingRules.ChunkQuantity(0, 4));
        Assert.Null(AddOnPackagingRules.ValidateSelection([AddOnPackagingEffect.Replace, AddOnPackagingEffect.Add, AddOnPackagingEffect.Add]));
    }

    private static Func<IServiceProvider, IPackingService> sp_Packing(AppHarness _) => sp => sp.GetRequiredService<IPackingService>();
}
