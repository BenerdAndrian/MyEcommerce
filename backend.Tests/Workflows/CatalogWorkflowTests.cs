using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Lỗi tìm thấy bằng live E2E trên dev DB (s12): catalog admin qua service thật (DI thật, SQLite).
public class CatalogWorkflowTests
{
    private const int AdminId = 1;

    private static async Task<AppHarness> AdminAppAsync()
    {
        var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        return app;
    }

    [Fact]
    public async Task Brand_without_logo_or_website_is_created()
    {
        await using var app = await AdminAppAsync();

        var brand = await app.RunAsync(sp => sp.GetRequiredService<IBrandService>().CreateBrandAsync(new CreateBrandDto { Name = "No Logo Brand" }));

        await using var db = app.CreateDbContext();
        var row = await db.Set<Brand>().AsNoTracking().SingleAsync(x => x.Id == brand.Id);
        Assert.Null(row.LogoUrl);
        Assert.Null(row.WebsiteUrl);
    }

    [Fact]
    public async Task Attributes_product_attributes_and_variant_specifications_are_persisted()
    {
        await using var app = await AdminAppAsync();
        IAttributeService Attributes(IServiceProvider sp) => sp.GetRequiredService<IAttributeService>();

        var battery = await app.RunAsync(sp => Attributes(sp).CreateAttributeAsync(new CreateAttributeDto { Name = "Pin (mAh)", Unit = "mAh", DataType = AttributeDataType.Integer }));
        Assert.True(battery.AttributeId > 0);
        Assert.Contains(await app.RunAsync(sp => Attributes(sp).GetAllAttributesAsync()), x => x.Name == "Pin (mAh)");
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Attributes(sp).CreateAttributeAsync(new CreateAttributeDto { Name = "Pin (mAh)", DataType = AttributeDataType.Integer })));

        var products = (IServiceProvider sp) => sp.GetRequiredService<IProductAttributeService>();
        await app.RunAsync(sp => products(sp).CreateAsync(1, new CreateProductAttributeDto { AttributeId = battery.AttributeId, ValueInt = 4000 }));
        Assert.Single(await app.RunAsync(sp => products(sp).GetByProductIdAsync(1)));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => products(sp).CreateAsync(1, new CreateProductAttributeDto { AttributeId = battery.AttributeId, ValueInt = 1 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => products(sp).CreateAsync(2, new CreateProductAttributeDto { AttributeId = battery.AttributeId, ValueString = "nhiều" })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => products(sp).CreateAsync(999, new CreateProductAttributeDto { AttributeId = battery.AttributeId, ValueInt = 1 })));

        var specs = (IServiceProvider sp) => sp.GetRequiredService<IProductVariantSpecificationService>();
        await app.RunAsync(sp => specs(sp).CreateAsync(1, new CreateProductVariantSpecificationDto { SpecificationId = battery.AttributeId, ValueInt = 3900 }));
        Assert.Single(await app.RunAsync(sp => specs(sp).GetByProductVariantIdAsync(1)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => specs(sp).CreateAsync(999, new CreateProductVariantSpecificationDto { SpecificationId = battery.AttributeId, ValueInt = 1 })));

        // Đang được dùng → 409, không phải 500
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Attributes(sp).DeleteAttributeAsync(battery.AttributeId)));
    }

    [Fact]
    public async Task Variant_with_a_single_option_value_is_created_and_skus_are_unique_everywhere()
    {
        await using var app = await AdminAppAsync();

        var product = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto { ProductName = "Tai nghe test", Description = "d", CategoryID = 1, HasOptions = true }));
        var option = await app.RunAsync(sp => sp.GetRequiredService<IProductOptionService>().CreateProductOption(product.ProductID, new CreateProductOptionDto { Name = "Màu" }));
        var black = await app.RunAsync(sp => sp.GetRequiredService<IOptionValueService>().CreateAsync(option.ProductOptionID, new CreateOptionValueDto { ProductOptionID = option.ProductOptionID, Value = "Đen" }));

        // Trước đây controller in debug OptionValueIDs[1] → 500 với 1 option value; service này phải tạo được
        var variant = await app.RunAsync(sp => sp.GetRequiredService<IProductVariantService>().CreateAsync(product.ProductID,
            new CreateProductVariantDto { SKU = "HP-BLK", Price = 500000, OptionValueIDs = [black.OptionValueID] }));
        Assert.True(variant.ProductVariantID > 0);

        // SKU đã có ở sản phẩm khác (seed: IP15-BLK-128 thuộc product 1) → từ chối
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IProductVariantService>().CreateAsync(product.ProductID,
            new CreateProductVariantDto { SKU = "IP15-BLK-128", Price = 1, OptionValueIDs = [] })));

        // Trường hợp cũ lọt: SKU nằm ở variant có Id trùng productId
        await using var db = app.CreateDbContext();
        var skuOfVariantWithProductId = (await db.Set<ProductVariants>().AsNoTracking().SingleAsync(x => x.Id == product.ProductID)).SKU;
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IProductVariantService>().CreateAsync(product.ProductID,
            new CreateProductVariantDto { SKU = skuOfVariantWithProductId, Price = 1, OptionValueIDs = [] })));

        // Chặn ở DB nữa (unique index)
        db.Set<ProductVariants>().Add(new ProductVariants { ProductID = product.ProductID, SKU = "HP-BLK", Price = 1 });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Product_list_survives_products_without_variants_and_counts_a_single_unit_as_in_stock()
    {
        await using var app = await AdminAppAsync();
        var empty = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto { ProductName = "Chưa có variant", Description = "d", CategoryID = 1, HasOptions = true }));

        // Variant 1 còn đúng 1 đơn vị bán được ở mọi kho
        await using (var db = app.CreateDbContext())
        {
            foreach (var stock in await db.Set<es.Stock>().Where(x => x.ProductVariantID == 1 || x.ProductVariantID == 2).ToListAsync())
            {
                stock.OnHand = stock.ProductVariantID == 1 && stock.WarehouseID == 1 ? 1 : 0;
                stock.ReservedQuantity = 0;
            }
            await db.SaveChangesAsync();
        }

        var list = (await app.RunAsync(sp => sp.GetRequiredService<IProductService>().GetProductsAsync(new ProductQueryDto { PageSize = 100 }))).Items;

        var noVariants = Assert.Single(list, x => x.ProductID == empty.ProductID);
        Assert.Equal(0m, noVariants.MinPrice);
        Assert.False(noVariants.onStock);
        Assert.True(Assert.Single(list, x => x.ProductID == 1).onStock);
    }

    [Fact]
    public async Task Tags_are_created_and_duplicates_conflict()
    {
        await using var app = await AdminAppAsync();
        var tags = (IServiceProvider sp) => sp.GetRequiredService<ITagService>();

        await app.RunAsync(sp => tags(sp).CreateTag(new CreateTagDto { TagCode = "hot", Title = "Bán chạy", Description = "d", Slug = "hot" }));
        Assert.Contains(await app.RunAsync(sp => tags(sp).GetAllTags()), x => x.TagCode == "hot");
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => tags(sp).CreateTag(new CreateTagDto { TagCode = "hot", Title = "Khác", Description = "d", Slug = "khac" })));
    }

    [Fact]
    public async Task Shipping_method_activation_is_persisted()
    {
        await using var app = await AdminAppAsync();
        var methods = (IServiceProvider sp) => sp.GetRequiredService<IShippingMethodService>();

        await app.RunAsync(sp => methods(sp).UpdateShippingMethodDeActiveAsync(2));
        await using (var db = app.CreateDbContext())
            Assert.False((await db.Set<es.ShippingMethod>().AsNoTracking().SingleAsync(x => x.Id == 2)).IsActive);

        await app.RunAsync(sp => methods(sp).UpdateShippingMethodActiveAsync(2));
        await using (var db = app.CreateDbContext())
            Assert.True((await db.Set<es.ShippingMethod>().AsNoTracking().SingleAsync(x => x.Id == 2)).IsActive);
    }
}
