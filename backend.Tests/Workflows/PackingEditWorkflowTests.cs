using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Kho chỉnh đóng gói trước khi xác nhận (s15d, coverage Fullfillments 58 %): gộp/tách parcel, tách shipment,
// xóa shipment/parcel trả hàng về "chưa đóng gói", tạo/sửa parcel trong phần đã phân bổ, nhập spec thực tế
// (quá khổ theo ParcelLimitRules, gồm tổng 3 chiều), shipment đã xác nhận thì khóa mọi chỉnh sửa.
// Số lượng không hardcode: đọc từ đơn thật tạo qua checkout của harness.
public class PackingEditWorkflowTests
{
    private const int WarehouseId = 1;

    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();

    private static Task<T> Run<T>(AppHarness app, Func<IPackingService, Task<T>> call) =>
        app.RunAsync(sp => call(Packing(sp)));

    private static Task<ShipmentDto> ShipmentAsync(AppHarness app, int shipmentId) =>
        Run(app, p => p.GetShipmentAsync(shipmentId, default));

    private static Task<PackingDetailDto> DetailAsync(AppHarness app, int orderId) =>
        Run(app, p => p.GetPackingDetailAsync(orderId, WarehouseId, default));

    // Đơn đang đóng gói, mọi hàng trong 1 parcel (gộp nếu checkout chia nhiều parcel)
    internal static async Task<(AppHarness App, int OrderId, int ShipmentId, ParcelDto Parcel)> OneParcelAsync()
    {
        var (app, orderId, shipmentId) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        var shipment = await ShipmentAsync(app, shipmentId);
        Assert.True(shipment.TotalItemQuantity >= 2, "đơn test cần ít nhất 2 sản phẩm để tách");

        if (shipment.Parcels.Count > 1)
        {
            var merged = await Run(app, p => p.MergeParcelsAsync(shipmentId,
                new MergeParcelRequest { ParcelIds = shipment.Parcels.Select(x => x.ParcelId).ToList() }, default));
            Assert.Single(merged);
        }

        var parcel = (await ShipmentAsync(app, shipmentId)).Parcels.Single();
        Assert.Equal(shipment.TotalItemQuantity, parcel.TotalItemQuantity);
        return (app, orderId, shipmentId, parcel);
    }

    private static Task<List<ParcelDto>> SplitOneAsync(AppHarness app, int shipmentId, int parcelId, int variantId, int quantity = 1) =>
        Run(app, p => p.SplitParcelAsync(shipmentId, parcelId,
            new SplitParcelRequest { ParcelItems = [new() { ProductVariantId = variantId, Quantity = quantity }] }, default));

    [Fact]
    public async Task Split_and_merge_parcels_keep_quantities_and_recalculate_specs()
    {
        var (app, _, shipmentId, parcel) = await OneParcelAsync();
        await using var _d = app;
        var total = parcel.TotalItemQuantity;
        var variant = parcel.Items.First().ProductVariantId;

        var split = await SplitOneAsync(app, shipmentId, parcel.ParcelId, variant);
        Assert.Equal(2, split.Count);
        Assert.Equal(total, split.Sum(x => x.TotalItemQuantity));
        var moved = split.Single(x => x.ParcelId != parcel.ParcelId);
        Assert.Equal(variant, Assert.Single(moved.Items).ProductVariantId);
        Assert.All(split, x => Assert.True(x.FinalSpec.TotalWeight > 0));   // spec tính lại từ PackagingSpec

        // Lưu thật (đọc lại ở scope mới)
        var reloaded = await ShipmentAsync(app, shipmentId);
        Assert.Equal(2, reloaded.ParcelCount);
        Assert.Equal(total, reloaded.TotalItemQuantity);

        // Không tách hết hàng, không tách variant không có / quá số lượng
        await Assert.ThrowsAsync<BadRequestException>(() => SplitOneAsync(app, shipmentId, moved.ParcelId, variant));
        await Assert.ThrowsAsync<BadRequestException>(() => SplitOneAsync(app, shipmentId, parcel.ParcelId, 999999));
        await Assert.ThrowsAsync<BadRequestException>(() => SplitOneAsync(app, shipmentId, parcel.ParcelId, variant, total + 1));
        await Assert.ThrowsAsync<NotFoundException>(() => SplitOneAsync(app, shipmentId, 999999, variant));

        // Gộp: cần 2 parcel khác nhau của chính shipment
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.MergeParcelsAsync(shipmentId,
            new MergeParcelRequest { ParcelIds = [parcel.ParcelId, parcel.ParcelId] }, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.MergeParcelsAsync(shipmentId,
            new MergeParcelRequest { ParcelIds = [parcel.ParcelId, 999999] }, default)));

        var merged = await Run(app, p => p.MergeParcelsAsync(shipmentId,
            new MergeParcelRequest { ParcelIds = [moved.ParcelId, parcel.ParcelId] }, default));
        var target = Assert.Single(merged);
        Assert.Equal(Math.Min(parcel.ParcelId, moved.ParcelId), target.ParcelId);   // gộp vào parcel Id nhỏ nhất
        Assert.Equal(total, target.TotalItemQuantity);
        Assert.Equal(target.Items.Count, target.Items.Select(x => x.ProductVariantId).Distinct().Count());   // dòng cùng hàng được gộp
    }

    [Fact]
    public async Task Split_shipment_moves_items_and_shipping_cost_and_deleting_it_returns_items_to_remaining()
    {
        var (app, orderId, shipmentId, parcel) = await OneParcelAsync();
        await using var _d = app;
        var before = await ShipmentAsync(app, shipmentId);
        var variant = parcel.Items.First().ProductVariantId;

        SplitShipmentDto Move(int parcelId, int quantity) => new()
        {
            Parcels = [new() { ParcelId = parcelId, Items = [new() { ProductVariantId = variant, Quantity = quantity }] }]
        };

        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.SplitShipmentAsync(shipmentId, new SplitShipmentDto(), default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.SplitShipmentAsync(shipmentId, new SplitShipmentDto
        {
            Parcels = [new() { ParcelId = parcel.ParcelId, Items = [new() { ProductVariantId = variant, Quantity = 1 }] },
                       new() { ParcelId = parcel.ParcelId, Items = [new() { ProductVariantId = variant, Quantity = 1 }] }]
        }, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.SplitShipmentAsync(shipmentId, Move(999999, 1), default)));

        var shipments = await Run(app, p => p.SplitShipmentAsync(shipmentId, Move(parcel.ParcelId, 1), default));
        Assert.Equal(2, shipments.Count);
        Assert.Equal(before.TotalItemQuantity, shipments.Sum(x => x.TotalItemQuantity));
        Assert.Equal(before.CheckoutShippingRate, shipments.Sum(x => x.CheckoutShippingRate));   // phí ship checkout đi theo hàng
        var newShipment = shipments.Single(x => x.ShipmentId != shipmentId);
        Assert.Equal(1, newShipment.TotalItemQuantity);
        Assert.Equal(before.CheckoutShippingMethod, newShipment.CheckoutShippingMethod);
        Assert.Equal(2, (await DetailAsync(app, orderId)).ShipmentCount);

        // Shipment mới chỉ có 1 hàng: không chuyển toàn bộ được
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.SplitShipmentAsync(newShipment.ShipmentId,
            Move(newShipment.Parcels.Single().ParcelId, 1), default)));

        // Xóa shipment mới → hàng về "chưa đóng gói"
        Assert.True(await Run(app, p => p.DeleteShipmentAsync(newShipment.ShipmentId, default)));
        var detail = await DetailAsync(app, orderId);
        Assert.Equal(1, detail.ShipmentCount);
        Assert.Equal(1, Assert.Single(detail.RemainingItems).Quantity);
        Assert.Equal(variant, detail.RemainingItems[0].ProductVariantId);

        // Đóng gói lại phần còn lại thành parcel mới; vượt phần còn lại → 400
        var created = await Run(app, p => p.CreateParcelAsync(shipmentId,
            new CreateParcelRequest { CreateParcelItems = [new() { ProductVariantId = variant, Quantity = 1 }] }, default));
        Assert.Equal(1, created.TotalItemQuantity);
        Assert.Empty((await DetailAsync(app, orderId)).RemainingItems);
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.CreateParcelAsync(shipmentId,
            new CreateParcelRequest { CreateParcelItems = [new() { ProductVariantId = variant, Quantity = 1 }] }, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.CreateShipmentAsync(orderId, WarehouseId, default)));

        // Sửa parcel: chỉ trong phần đã phân bổ, chỉ variant của đơn
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.UpdateParcelAsync(shipmentId, created.ParcelId,
            new UpdateParcelRequest { UpdateParcelItem = [new() { ProductVariantId = variant, Quantity = 2 }] }, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.UpdateParcelAsync(shipmentId, created.ParcelId,
            new UpdateParcelRequest { UpdateParcelItem = [new() { ProductVariantId = 999999, Quantity = 1 }] }, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.UpdateParcelAsync(shipmentId, created.ParcelId,
            new UpdateParcelRequest { UpdateParcelItem = [] }, default)));

        // Xóa parcel → hàng lại "chưa đóng gói"; tạo shipment mới cho phần đó được
        Assert.True(await Run(app, p => p.DeleteParcelAsync(shipmentId, created.ParcelId, default)));
        Assert.Single((await DetailAsync(app, orderId)).RemainingItems);
        var empty = await Run(app, p => p.CreateShipmentAsync(orderId, WarehouseId, default));
        Assert.Equal(0, empty.ParcelCount);
    }

    // 2026-11-07: "dùng quy cách mặc định" bỏ kích thước nhập tay; hàng thiếu quy cách (vd. quà tặng chưa khai) không làm
    // kiện tạo lại mất kích thước của phần hàng còn lại (trước đây cả kiện về 0 vì Calculate trả null)
    [Fact]
    public async Task Reset_spec_restores_the_default_and_items_without_spec_do_not_zero_a_recreated_parcel()
    {
        var (app, orderId, shipmentId, parcel) = await OneParcelAsync();
        await using var _d = app;
        var original = parcel.FinalSpec;
        Assert.True(original.TotalWeight > 0);

        await Run(app, p => p.UpdateParcelSpecAsync(shipmentId, parcel.ParcelId,
            new UpdateParcelSpecRequest { ActualLength = 30, ActualWidth = 20, ActualHeight = 10, ActualWeight = 4321 }, default));
        var reset = await Run(app, p => p.ResetParcelSpecAsync(shipmentId, parcel.ParcelId, default));
        Assert.False(reset.IsManuallyAdjusted);
        Assert.Equal(original.TotalWeight, reset.FinalSpec.TotalWeight);
        Assert.Equal(original.Length, reset.FinalSpec.Length);
        Assert.Equal(original.Height, reset.FinalSpec.Height);
        await Assert.ThrowsAsync<NotFoundException>(() => Run(app, p => p.ResetParcelSpecAsync(shipmentId, 999999, default)));

        // Một hàng mất quy cách → xóa kiện, tạo lại: vẫn có kích thước của hàng kia + cảnh báo nêu hàng thiếu
        var variants = parcel.Items.Select(x => x.ProductVariantId).Distinct().ToList();
        Assert.True(variants.Count >= 2, "đơn test cần 2 hàng khác nhau");
        var withoutSpec = variants[1];
        await using (var db = app.CreateDbContext())
        {
            foreach (var spec in db.Set<PackagingSpec>().Where(x => x.ProductVariantId == withoutSpec))
                spec.IsActive = false;
            await db.SaveChangesAsync();
        }

        Assert.True(await Run(app, p => p.DeleteParcelAsync(shipmentId, parcel.ParcelId, default)));
        var remaining = (await DetailAsync(app, orderId)).RemainingItems;
        var created = await Run(app, p => p.CreateParcelAsync(shipmentId, new CreateParcelRequest
        {
            CreateParcelItems = remaining.Select(x => new CreateParcelItem
                { OrderItemId = x.OrderItemId, ProductVariantId = x.ProductVariantId, Quantity = x.Quantity }).ToList()
        }, default));
        Assert.True(created.FinalSpec.TotalWeight > 0);
        Assert.True(created.FinalSpec.TotalWeight < original.TotalWeight);
        var warning = Assert.Single(created.Warnings);
        Assert.Equal(nameof(ParcelEstimateStatus.MissingPackagingSpec), warning.Code);
        Assert.Contains("Chưa có quy cách đóng gói", warning.Message);

        // Màn kho biết có bắt buộc quét không (setting Packing.RequireScanBeforeConfirm, mặc định 0)
        Assert.False((await ShipmentAsync(app, shipmentId)).ScanRequired);
    }

    [Fact]
    public async Task Actual_spec_marks_manual_and_oversized_and_confirmed_shipments_are_locked()
    {
        var (app, _, shipmentId, parcel) = await OneParcelAsync();
        await using var _d = app;
        var variant = parcel.Items.First().ProductVariantId;
        var split = await SplitOneAsync(app, shipmentId, parcel.ParcelId, variant);
        var other = split.Single(x => x.ParcelId != parcel.ParcelId);

        Task<ParcelDto> Spec(int parcelId, decimal l, decimal w, decimal h, decimal kg) =>
            Run(app, p => p.UpdateParcelSpecAsync(shipmentId, parcelId,
                new UpdateParcelSpecRequest { ActualLength = l, ActualWidth = w, ActualHeight = h, ActualWeight = kg }, default));

        await Assert.ThrowsAsync<BadRequestException>(() => Spec(parcel.ParcelId, 0, 10, 10, 100));
        await Assert.ThrowsAsync<BadRequestException>(() => Spec(parcel.ParcelId, 10, 10, 10, -1));

        var normal = await Spec(parcel.ParcelId, 30, 20, 10, 1000);
        Assert.True(normal.IsManuallyAdjusted);
        Assert.False(normal.IsOversized);
        Assert.Equal(30, normal.FinalSpec.Length);
        Assert.Equal(1000, normal.FinalSpec.TotalWeight);

        // Mỗi chiều trong giới hạn nhưng tổng 3 chiều vượt MaxParcelDimensionSum (fixture) → quá khổ
        var config = await LimitsAsync(app);
        var side = config.MaxParcelDimensionSum / 3 + 1;
        Assert.True(side <= config.MaxParcelLength && side <= config.MaxParcelWidth && side <= config.MaxParcelHeight);
        var bulky = await Spec(other.ParcelId, side, side, side, 1000);
        Assert.True(bulky.IsOversized);
        Assert.Contains(bulky.Warnings, x => x.Code == nameof(ParcelEstimateStatus.Oversized));

        // Không gộp parcel thường với parcel quá khổ
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.MergeParcelsAsync(shipmentId,
            new MergeParcelRequest { ParcelIds = [parcel.ParcelId, other.ParcelId] }, default)));

        await Spec(other.ParcelId, 20, 20, 10, 500);
        await Run(app, p => p.ConfirmPackingShipmentAsync(shipmentId, default));

        // Đã xác nhận đóng gói → khóa chỉnh sửa
        await Assert.ThrowsAsync<BadRequestException>(() => Spec(parcel.ParcelId, 30, 20, 10, 1000));
        await Assert.ThrowsAsync<BadRequestException>(() => SplitOneAsync(app, shipmentId, parcel.ParcelId, variant));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.MergeParcelsAsync(shipmentId,
            new MergeParcelRequest { ParcelIds = [parcel.ParcelId, other.ParcelId] }, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.DeleteParcelAsync(shipmentId, other.ParcelId, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.DeleteShipmentAsync(shipmentId, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, p => p.UpdateShipmentAsync(shipmentId,
            new UpdateShipmentRequest { TrackingNumber = "X" }, default)));
    }

    private static async Task<ParcelSystemConfig> LimitsAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return db.Set<ParcelSystemConfig>().OrderByDescending(x => x.Id).First();
    }

    [Fact]
    public async Task Checkout_parcel_estimate_splits_when_only_the_dimension_sum_is_exceeded()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        var config = await LimitsAsync(app);

        // Hộp L×W×H; xếp chồng theo chiều cao. n hộp: cao n·H ≤ MaxHeight nhưng L + W + n·H > tổng tối đa
        const decimal box = 100m, thin = 20m;
        var n = (int)Math.Floor(config.MaxParcelHeight / thin);
        Assert.True(box <= config.MaxParcelLength && box + box + n * thin > config.MaxParcelDimensionSum);

        var item = new ProductVariantInOrder
        {
            ProductVariantId = 1, ProductID = 1, SKU = "T", Quantity = n,
            PackagingSpec = new PackagingSpec { Length = box, Width = box, Height = thin, Weight = 100 }
        };
        var parcels = await app.RunAsync(sp => sp.GetRequiredService<IParcelSplitter>().SplitAsync([item]));

        Assert.True(parcels.Count > 1);
        Assert.Equal(n, parcels.Sum(x => x.EstimatedItems.Sum(i => i.Quantity)));
        Assert.All(parcels, x => Assert.False(ParcelLimitRules.ExceedsLimits(x.ParcelHeight, x.ParcelWeight, x.ParcelLength, x.ParcelWidth, config)));
    }

    [Theory]
    [InlineData(50, 50, 50, 1000, 300, false)]
    [InlineData(101, 100, 100, 1000, 300, true)]    // tổng 301 > 300, từng chiều ≤ 150
    [InlineData(101, 100, 100, 1000, 0, false)]     // 0 = không giới hạn tổng
    [InlineData(151, 10, 10, 1000, 300, true)]      // một chiều vượt
    [InlineData(10, 10, 10, 30_001, 300, true)]     // cân nặng vượt
    public void Parcel_limits_include_the_dimension_sum(decimal l, decimal w, decimal h, decimal weight, decimal sum, bool exceeds)
    {
        var config = new ParcelSystemConfig
        {
            MaxParcelLength = 150, MaxParcelWidth = 150, MaxParcelHeight = 150, MaxParcelWeight = 30_000, MaxParcelDimensionSum = sum
        };
        Assert.Equal(exceeds, ParcelLimitRules.ExceedsLimits(h, weight, l, w, config));
    }
}
