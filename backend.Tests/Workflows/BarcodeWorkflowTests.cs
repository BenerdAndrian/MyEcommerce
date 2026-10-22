using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// P4 mã vạch (design/procurement.md §8): mã trên variant (GS1 có số kiểm tra hoặc mã nội bộ), tra mã quét, quét xác nhận
// đúng hàng khi đóng gói (bắt buộc khi bật Packing.RequireScanBeforeConfirm) và khi nhận hàng PO.
public class BarcodeWorkflowTests
{
    private const int WarehouseId = 1;

    private static IProductVariantService Variants(IServiceProvider sp) => sp.GetRequiredService<IProductVariantService>();
    private static IVariantLookupService Lookup(IServiceProvider sp) => sp.GetRequiredService<IVariantLookupService>();
    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();

    private static async Task<GetProductVariantResponseDto> SetBarcodeAsync(AppHarness app, int variantId, string? barcode)
    {
        await using var db = app.CreateDbContext();
        var variant = await db.Set<ProductVariants>().Include(x => x.ProductVariantValues).SingleAsync(x => x.Id == variantId);
        return await app.RunAsync(sp => Variants(sp).UpdateAsync(variantId, new UpdateProductVariantDto
        {
            SKU = variant.SKU,
            Price = variant.Price,
            Barcode = barcode,
            OptionValueIDs = variant.ProductVariantValues.Select(x => x.OptionValueID).ToList()
        }));
    }

    private static async Task<string> SkuAsync(AppHarness app, int variantId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<ProductVariants>().Where(x => x.Id == variantId).Select(x => x.SKU).SingleAsync();
    }

    [Fact]
    public void Barcode_rules_validate_gs1_check_digits_and_internal_codes()
    {
        Assert.Equal("4006381333931", BarcodeRules.NormalizeForStorage(" 4006381333931 "));   // EAN-13
        Assert.Equal("036000291452", BarcodeRules.NormalizeForStorage("036000291452"));        // UPC-A
        Assert.Equal("96385074", BarcodeRules.NormalizeForStorage("96385074"));                // EAN-8
        Assert.Equal("SP12-A", BarcodeRules.NormalizeForStorage("sp12-a"));                    // nội bộ
        Assert.Equal("123456", BarcodeRules.NormalizeForStorage("123456"));                    // số nhưng không phải độ dài GS1
        Assert.Null(BarcodeRules.NormalizeForStorage("  "));

        Assert.Throws<BadRequestException>(() => BarcodeRules.NormalizeForStorage("4006381333932"));   // sai số kiểm tra
        Assert.Throws<BadRequestException>(() => BarcodeRules.NormalizeForStorage("AB C1"));
        Assert.Throws<BadRequestException>(() => BarcodeRules.NormalizeForStorage("AB1"));
        Assert.Throws<BadRequestException>(() => BarcodeRules.NormalizeForStorage(new string('A', 51)));

        // P4b: EAN-13 nội bộ 20–29 + Id + số kiểm tra hợp lệ; lần thử khác → mã khác; tiền tố ngoài 20–29 bị từ chối
        var internal1 = BarcodeRules.InternalEan13("20", 1);
        Assert.Equal("2000000000015", internal1);
        Assert.Equal(internal1, BarcodeRules.NormalizeForStorage(internal1));
        Assert.NotEqual(internal1, BarcodeRules.InternalEan13("20", 1, attempt: 1));
        Assert.StartsWith("29", BarcodeRules.InternalEan13("29", 123456));
        Assert.Throws<InvalidOperationException>(() => BarcodeRules.InternalEan13("30", 1));
        Assert.Throws<InvalidOperationException>(() => BarcodeRules.InternalEan13("2", 1));
    }

    [Fact]
    public async Task Variant_barcodes_are_unique_never_clash_with_skus_and_resolve_on_lookup()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var sku1 = await SkuAsync(app, 1);
        var sku2 = await SkuAsync(app, 2);

        var set = await SetBarcodeAsync(app, 1, "4006381333931");
        Assert.Equal("4006381333931", set.Barcode);
        Assert.Equal("4006381333931", (await SetBarcodeAsync(app, 1, null)).Barcode);   // null = giữ

        await Assert.ThrowsAsync<ConflictException>(() => SetBarcodeAsync(app, 2, "4006381333931"));   // trùng mã vạch
        await Assert.ThrowsAsync<ConflictException>(() => SetBarcodeAsync(app, 2, sku1));              // trùng SKU variant khác
        await Assert.ThrowsAsync<BadRequestException>(() => SetBarcodeAsync(app, 2, "4006381333932"));
        // SKU mới trùng mã vạch của variant khác → 409
        await using (var db = app.CreateDbContext())
        {
            var v2 = await db.Set<ProductVariants>().Include(x => x.ProductVariantValues).SingleAsync(x => x.Id == 2);
            await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Variants(sp).UpdateAsync(2, new UpdateProductVariantDto
                { SKU = "4006381333931", Price = v2.Price, OptionValueIDs = v2.ProductVariantValues.Select(x => x.OptionValueID).ToList() })));
        }

        // Tra mã: mã vạch, SKU (không phân biệt hoa thường), không có
        app.ActAs(9, "Warehouse");
        var byBarcode = await app.RunAsync(sp => Lookup(sp).LookupAsync(" 4006381333931 "));
        Assert.Equal((1, "Barcode", sku1), (byBarcode.ProductVariantId, byBarcode.MatchedBy, byBarcode.Sku));
        var bySku = await app.RunAsync(sp => Lookup(sp).LookupAsync(sku2.ToLowerInvariant()));
        Assert.Equal((2, "Sku"), (bySku.ProductVariantId, bySku.MatchedBy));
        Assert.False(string.IsNullOrEmpty(bySku.ProductName));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Lookup(sp).LookupAsync("KHONG-CO-MA")));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Lookup(sp).LookupAsync(" ")));

        // "" = xóa mã → mã cũ dùng lại được cho variant khác
        app.ActAs(1, "Admin");
        Assert.Null((await SetBarcodeAsync(app, 1, "")).Barcode);
        Assert.Equal("4006381333931", (await SetBarcodeAsync(app, 2, "4006381333931")).Barcode);
    }

    [Fact]
    public async Task Packing_scan_catches_wrong_items_and_is_required_when_the_setting_is_on()
    {
        var (app, _, shipmentId) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        await using var _d = app;
        var shipment = await app.RunAsync(sp => Packing(sp).GetShipmentAsync(shipmentId, default));
        if (shipment.Parcels.Count > 1)
            await app.RunAsync(sp => Packing(sp).MergeParcelsAsync(shipmentId,
                new MergeParcelRequest { ParcelIds = shipment.Parcels.Select(x => x.ParcelId).ToList() }, default));
        var parcel = (await app.RunAsync(sp => Packing(sp).GetShipmentAsync(shipmentId, default))).Parcels.Single();
        Assert.True(parcel.Items.Count >= 2, "đơn test cần 2 variant");
        var first = parcel.Items[0];
        var second = parcel.Items[1];

        await SetBarcodeAsync(app, first.ProductVariantId, "8934563123451");
        await app.ActAsAdminOperatorAsync(1);
        Task<ParcelDto> Scan(string code, int quantity = 1) =>
            app.RunAsync(sp => Packing(sp).ScanParcelItemAsync(shipmentId, parcel.ParcelId, new ScanParcelItemRequest { Code = code, Quantity = quantity }, default));

        // Sai hàng / mã rỗng / dư số lượng
        await Assert.ThrowsAsync<BadRequestException>(() => Scan("KHONG-THUOC-KIEN"));
        await Assert.ThrowsAsync<BadRequestException>(() => Scan(" "));
        await Assert.ThrowsAsync<BadRequestException>(() => Scan("8934563123451", first.Quantity + 1));

        var afterOne = await Scan("8934563123451");
        Assert.Equal(1, afterOne.Items.Single(x => x.ProductVariantId == first.ProductVariantId).ScannedQuantity);
        Assert.False(afterOne.ScanComplete);

        // Bật bắt buộc quét: chưa đủ → không xác nhận được
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.PackingRequireScanBeforeConfirm, 1, "Bắt buộc quét (test)"));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Packing(sp).ConfirmPackingShipmentAsync(shipmentId, default)));

        // Quét nhầm → làm lại; quét đủ (mã vạch cho hàng 1, SKU cho hàng còn lại)
        var reset = await app.RunAsync(sp => Packing(sp).ResetParcelScansAsync(shipmentId, parcel.ParcelId, default));
        Assert.All(reset.Items, x => Assert.Equal(0, x.ScannedQuantity));
        await Scan("8934563123451", first.Quantity);
        await Assert.ThrowsAsync<BadRequestException>(() => Scan("8934563123451"));   // đã đủ
        ParcelDto last = null!;
        foreach (var item in parcel.Items.Skip(1))
            last = await Scan(item.Sku!.ToLowerInvariant(), item.Quantity);
        Assert.True(last.ScanComplete);
        await using (var db = app.CreateDbContext())
            Assert.Equal(parcel.TotalItemQuantity, await db.Set<ParcelItem>().Where(x => EF.Property<int?>(x, "ParcelId") == parcel.ParcelId).SumAsync(x => x.ScannedQuantity));

        // Tách 1 sản phẩm sang kiện mới: phần chuyển đi phải quét lại, kiện cũ vẫn đủ
        var split = await app.RunAsync(sp => Packing(sp).SplitParcelAsync(shipmentId, parcel.ParcelId,
            new SplitParcelRequest { ParcelItems = [new() { ProductVariantId = second.ProductVariantId, Quantity = 1 }] }, default));
        var moved = split.Single(x => x.ParcelId != parcel.ParcelId);
        Assert.True(split.Single(x => x.ParcelId == parcel.ParcelId).ScanComplete);
        Assert.False(moved.ScanComplete);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Packing(sp).ConfirmPackingShipmentAsync(shipmentId, default)));
        await app.RunAsync(sp => Packing(sp).ScanParcelItemAsync(shipmentId, moved.ParcelId, new ScanParcelItemRequest { Code = second.Sku }, default));

        await app.RunAsync(sp => Packing(sp).ConfirmPackingShipmentAsync(shipmentId, default));
        await Assert.ThrowsAsync<BadRequestException>(() => Scan("8934563123451"));   // đã khóa sau xác nhận
    }

    [Fact]
    public async Task Packing_confirm_does_not_require_scans_by_default()
    {
        var (app, _, shipmentId) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        await using var _d = app;
        await app.RunAsync(sp => Packing(sp).ConfirmPackingShipmentAsync(shipmentId, default));
    }

    [Fact]
    public async Task Receiving_resolves_scanned_codes_to_po_lines()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        await SetBarcodeAsync(app, 1, "96385074");
        var partner = await app.RunAsync(sp => sp.GetRequiredService<IPartnerService>().CreateAsync(new PartnerUpsertDto { Code = "SCAN", Name = "NCC quét mã", PartnerType = PartnerType.Supplier }));
        var orders = (IServiceProvider sp) => sp.GetRequiredService<IPurchaseOrderService>();
        var po = await app.RunAsync(sp => orders(sp).CreateAsync(new PurchaseOrderUpsertDto
        {
            PartnerId = partner.PartnerId, WarehouseId = WarehouseId,
            Lines = [new() { ProductVariantId = 1, OrderedQty = 5, UnitPrice = 10_000 }, new() { ProductVariantId = 3, OrderedQty = 4, UnitPrice = 20_000, SupplierSku = "ncc-777" }]
        }));
        await app.RunAsync(sp => orders(sp).IssueAsync(po.PurchaseOrderId));
        var line1 = po.Lines.Single(x => x.ProductVariantId == 1);
        var line3 = po.Lines.Single(x => x.ProductVariantId == 3);

        Assert.Equal(line1.LineId, (await app.RunAsync(sp => orders(sp).FindLineByCodeAsync(po.PurchaseOrderId, "96385074"))).LineId);
        var bySupplier = await app.RunAsync(sp => orders(sp).FindLineByCodeAsync(po.PurchaseOrderId, "NCC-777"));
        var sku1 = await SkuAsync(app, 1);
        var bySku = await app.RunAsync(sp => orders(sp).FindLineByCodeAsync(po.PurchaseOrderId, sku1));
        Assert.Equal((line3.LineId, line1.LineId, "96385074"), (bySupplier.LineId, bySku.LineId, bySku.Barcode));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => orders(sp).FindLineByCodeAsync(po.PurchaseOrderId, "KHONG-DAT")));

        // Phiếu nhập gửi bằng mã quét; trộn với id dòng; mã cùng dòng 2 lần → 400
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => orders(sp).CreateReceiptAsync(po.PurchaseOrderId, new CreateGoodsReceiptDto
            { Lines = [new() { Code = "96385074", DeliveredQty = 1 }, new() { PurchaseOrderLineId = line1.LineId, DeliveredQty = 1 }] })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => orders(sp).CreateReceiptAsync(po.PurchaseOrderId, new CreateGoodsReceiptDto
            { Lines = [new() { DeliveredQty = 1 }] })));
        var receipt = await app.RunAsync(sp => orders(sp).CreateReceiptAsync(po.PurchaseOrderId, new CreateGoodsReceiptDto
            { Lines = [new() { Code = "96385074", DeliveredQty = 5 }, new() { Code = "ncc-777", DeliveredQty = 2 }] }));
        Assert.Equal(7, receipt.Lines.Sum(x => x.AcceptedQty));
        var after = await app.RunAsync(sp => orders(sp).GetAsync(po.PurchaseOrderId));
        Assert.Equal((5, 2), (after.Lines.Single(x => x.LineId == line1.LineId).ReceivedQty, after.Lines.Single(x => x.LineId == line3.LineId).ReceivedQty));
    }

    private static IVariantBarcodeService Barcodes(IServiceProvider sp) => sp.GetRequiredService<IVariantBarcodeService>();

    [Fact]
    public async Task New_variants_get_an_internal_barcode_unless_one_is_given_and_old_ones_can_be_backfilled()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");

        // Hàng của shop / không nhãn: tự sinh từ Id; có mã hãng → giữ mã hãng
        var own = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(
            new CreateProductDto { ProductName = "Áo xưởng P4b", Description = "d", CategoryID = 1, Price = 100_000 }));
        var ownVariantId = Assert.IsType<int>(own.DefaultVariantId);
        await using (var db = app.CreateDbContext())
            Assert.Equal(BarcodeRules.InternalEan13("20", ownVariantId), await db.Set<ProductVariants>().Where(x => x.Id == ownVariantId).Select(x => x.Barcode).SingleAsync());
        var bought = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(
            new CreateProductDto { ProductName = "Hàng hãng P4b", Description = "d", CategoryID = 1, Price = 50_000 }));
        var boughtId = Assert.IsType<int>(bought.DefaultVariantId);
        Assert.Equal("036000291452", (await SetBarcodeAsync(app, boughtId, "036000291452")).Barcode);   // thay bằng mã hãng

        // Variant cũ (seed, chưa có mã): bổ sung 1 lần, gọi lại không đổi; mã đã có không bị ghi đè
        int missingBefore;
        await using (var db = app.CreateDbContext())
            missingBefore = await db.Set<ProductVariants>().CountAsync(x => x.Barcode == null);
        Assert.True(missingBefore > 0);
        Assert.Equal(missingBefore, await app.RunAsync(sp => Barcodes(sp).GenerateMissingAsync()));
        Assert.Equal(0, await app.RunAsync(sp => Barcodes(sp).GenerateMissingAsync()));
        await using (var db = app.CreateDbContext())
        {
            Assert.Equal("036000291452", await db.Set<ProductVariants>().Where(x => x.Id == boughtId).Select(x => x.Barcode).SingleAsync());
            Assert.Equal(BarcodeRules.InternalEan13("20", 2), await db.Set<ProductVariants>().Where(x => x.Id == 2).Select(x => x.Barcode).SingleAsync());
        }
    }

    [Fact]
    public async Task Internal_code_skips_a_number_already_typed_in_by_hand()
    {
        await using var app = new AppHarness(new Dictionary<string, string?> { ["Barcodes:InternalPrefix"] = "21" });
        app.ActAs(1, "Admin");
        int nextId;
        await using (var db = app.CreateDbContext())
            nextId = await db.Set<ProductVariants>().MaxAsync(x => x.Id) + 1;
        await SetBarcodeAsync(app, 1, BarcodeRules.InternalEan13("21", nextId));   // ai đó đã nhập tay đúng mã sắp sinh

        var created = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(
            new CreateProductDto { ProductName = "Va chạm mã P4b", Description = "d", CategoryID = 1, Price = 1 }));
        Assert.Equal(nextId, created.DefaultVariantId);
        await using (var db = app.CreateDbContext())
            Assert.Equal(BarcodeRules.InternalEan13("21", nextId, attempt: 1), await db.Set<ProductVariants>().Where(x => x.Id == nextId).Select(x => x.Barcode).SingleAsync());
    }

    [Fact]
    public async Task Extra_barcodes_resolve_everywhere_and_never_clash()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        await SetBarcodeAsync(app, 1, "4006381333931");
        var sku2 = await SkuAsync(app, 2);
        var partner = await app.RunAsync(sp => sp.GetRequiredService<IPartnerService>().CreateAsync(new PartnerUpsertDto { Code = "ALIAS", Name = "NCC mã phụ", PartnerType = PartnerType.Supplier }));

        // Mã thứ 2 của cùng hàng (nhà cung cấp khác in mã khác)
        var extra = await app.RunAsync(sp => Barcodes(sp).AddExtraAsync(1, new AddVariantBarcodeDto { Code = "96385074", Source = VariantBarcodeSource.Supplier, PartnerId = partner.PartnerId }));
        Assert.Equal("96385074", Assert.Single(await app.RunAsync(sp => Barcodes(sp).ListExtraAsync(1))).Code);

        // Không trùng: mã chính / SKU / mã phụ khác (cả 2 chiều), đối tác lạ 404, variant lạ 404, mã sai 400
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Barcodes(sp).AddExtraAsync(2, new AddVariantBarcodeDto { Code = "96385074" })));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Barcodes(sp).AddExtraAsync(2, new AddVariantBarcodeDto { Code = "4006381333931" })));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Barcodes(sp).AddExtraAsync(1, new AddVariantBarcodeDto { Code = sku2 })));
        await Assert.ThrowsAsync<ConflictException>(() => SetBarcodeAsync(app, 2, "96385074"));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Barcodes(sp).AddExtraAsync(1, new AddVariantBarcodeDto { Code = "ALIAS-1", PartnerId = 999999 })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Barcodes(sp).AddExtraAsync(999999, new AddVariantBarcodeDto { Code = "ALIAS-2" })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Barcodes(sp).AddExtraAsync(1, new AddVariantBarcodeDto { Code = "96385075" })));

        // Tra mã + nhận hàng PO bằng mã phụ
        var lookup = await app.RunAsync(sp => Lookup(sp).LookupAsync("96385074"));
        Assert.Equal((1, "ExtraBarcode", "4006381333931"), (lookup.ProductVariantId, lookup.MatchedBy, lookup.Barcode));
        var orders = (IServiceProvider sp) => sp.GetRequiredService<IPurchaseOrderService>();
        var po = await app.RunAsync(sp => orders(sp).CreateAsync(new PurchaseOrderUpsertDto
            { PartnerId = partner.PartnerId, WarehouseId = WarehouseId, Lines = [new() { ProductVariantId = 1, OrderedQty = 2, UnitPrice = 1 }] }));
        await app.RunAsync(sp => orders(sp).IssueAsync(po.PurchaseOrderId));
        var receipt = await app.RunAsync(sp => orders(sp).CreateReceiptAsync(po.PurchaseOrderId, new CreateGoodsReceiptDto { Lines = [new() { Code = "96385074", DeliveredQty = 2 }] }));
        Assert.Equal(2, receipt.Lines.Single().AcceptedQty);

        // Xóa mã phụ → không còn tra được, mã dùng lại được cho hàng khác
        await app.RunAsync(sp => Barcodes(sp).RemoveExtraAsync(1, extra.BarcodeId));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Barcodes(sp).RemoveExtraAsync(1, extra.BarcodeId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Lookup(sp).LookupAsync("96385074")));
        Assert.Equal("96385074", (await SetBarcodeAsync(app, 2, "96385074")).Barcode);
    }

    [Fact]
    public async Task Packing_scan_accepts_an_extra_barcode()
    {
        var (app, _, shipmentId) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        await using var _d = app;
        var parcel = (await app.RunAsync(sp => Packing(sp).GetShipmentAsync(shipmentId, default))).Parcels.First();
        var item = parcel.Items.First();
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Barcodes(sp).AddExtraAsync(item.ProductVariantId, new AddVariantBarcodeDto { Code = "TEM-CU-001", Source = VariantBarcodeSource.Internal }));

        await app.ActAsAdminOperatorAsync(1);
        var scanned = await app.RunAsync(sp => Packing(sp).ScanParcelItemAsync(shipmentId, parcel.ParcelId, new ScanParcelItemRequest { Code = "tem-cu-001" }, default));
        Assert.Equal(1, scanned.Items.First(x => x.ProductVariantId == item.ProductVariantId).ScannedQuantity);
    }
}
