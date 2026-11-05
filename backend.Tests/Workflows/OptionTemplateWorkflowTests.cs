using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// O2 + O3 (user duyệt 5.4 C + lộ trình): thư viện mẫu option độc lập, danh mục gợi ý mẫu option + thông số (bắt buộc),
// tạo sản phẩm kèm option từ mẫu (bản sao + liên kết truy vết) và thông số trong 1 request, xóa mẫu không đổi sản phẩm,
// sinh variant theo tổ hợp (bỏ qua tổ hợp đã có).
public class OptionTemplateWorkflowTests
{
    private static IOptionTemplateService Templates(IServiceProvider sp) => sp.GetRequiredService<IOptionTemplateService>();

    [Fact]
    public void Combination_and_sku_rules()
    {
        var combos = VariantCombinationRules.Combinations([[1, 2], [10, 11, 12]]);
        Assert.Equal(6, combos.Count);
        Assert.Equal([1, 10], combos[0]);
        Assert.Equal([2, 12], combos[^1]);
        Assert.Equal("DODO-XL", VariantCombinationRules.SkuPart(["Đỏ đô", "XL"]));
        Assert.Equal("DEN-SIZEM", VariantCombinationRules.SkuPart(["Đen", "Size M"]));
    }

    private sealed record Setup(AppHarness App, int CategoryId, OptionTemplateDto Color, OptionTemplateDto Size, int ScreenAttributeId);

    private static async Task<Setup> SetupAsync()
    {
        var app = new AppHarness();
        app.ActAs(1, "Admin");
        var category = await app.RunAsync(sp => sp.GetRequiredService<ICategoryService>().CreateCategory(new CreateCategoryDto { CategoryName = "Áo mẫu", CategoryDescription = "d" }));
        var color = await app.RunAsync(sp => Templates(sp).CreateAsync(new OptionTemplateUpsertDto { Name = "Màu", Values = ["Đen", "Trắng", "Đỏ", "Đen"] }));
        var size = await app.RunAsync(sp => Templates(sp).CreateAsync(new OptionTemplateUpsertDto { Name = "Size", Values = ["S", "M", "L"] }));
        var screen = await app.RunAsync(sp => sp.GetRequiredService<IAttributeService>().CreateAttributeAsync(new CreateAttributeDto { Name = "Chất liệu mẫu", DataType = AttributeDataType.String }));
        await app.RunAsync(sp => Templates(sp).SetCategoryOptionTemplatesAsync(category.CategoryID, [size.TemplateId, color.TemplateId]));
        await app.RunAsync(sp => Templates(sp).SetCategoryAttributesAsync(category.CategoryID,
            [new() { AttributeId = screen.AttributeId, Level = AttributeLevel.Product, IsRequired = true }]));
        return new Setup(app, category.CategoryID, color, size, screen.AttributeId);
    }

    [Fact]
    public async Task Templates_are_managed_independently_and_categories_suggest_them_in_order()
    {
        var s = await SetupAsync();
        await using var app = s.App;
        Assert.Equal(["Đen", "Trắng", "Đỏ"], s.Color.Values.Select(x => x.Value));   // trùng bị gộp, giữ thứ tự

        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Templates(sp).CreateAsync(new OptionTemplateUpsertDto { Name = "Màu" })));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Templates(sp).AddValueAsync(s.Color.TemplateId, new OptionTemplateValueUpsertDto { Value = "Đen" })));
        var withNavy = await app.RunAsync(sp => Templates(sp).AddValueAsync(s.Color.TemplateId, new OptionTemplateValueUpsertDto { Value = "Xanh" }));
        Assert.Equal("Xanh", withNavy.Values[^1].Value);
        var navyId = withNavy.Values[^1].TemplateValueId;
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Templates(sp).UpdateValueAsync(navyId, new OptionTemplateValueUpsertDto { Value = "Đỏ" })));
        await app.RunAsync(sp => Templates(sp).UpdateValueAsync(navyId, new OptionTemplateValueUpsertDto { Value = "Xanh navy", SortOrder = -1 }));

        var suggested = await app.RunAsync(sp => Templates(sp).GetCategoryTemplatesAsync(s.CategoryId));
        Assert.Equal(["Size", "Màu"], suggested.Options.Select(x => x.Name));
        Assert.Equal("Xanh navy", suggested.Options[1].Values[0].Value);
        var required = Assert.Single(suggested.Attributes);
        Assert.True(required.IsRequired);

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Templates(sp).SetCategoryOptionTemplatesAsync(s.CategoryId, [999999])));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Templates(sp).GetCategoryTemplatesAsync(999999)));
        Assert.Equal(2, (await app.RunAsync(sp => Templates(sp).GetAllAsync())).Count);
    }

    [Fact]
    public async Task Product_is_created_with_template_options_and_required_attributes_in_one_request()
    {
        var s = await SetupAsync();
        await using var app = s.App;
        Task<ProductResponseDto> Create(CreateProductDto dto) => app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(dto));
        var black = s.Color.Values.Single(x => x.Value == "Đen").TemplateValueId;
        var white = s.Color.Values.Single(x => x.Value == "Trắng").TemplateValueId;

        CreateProductDto Dto() => new()
        {
            ProductName = "Áo thun mẫu", Description = "d", CategoryID = s.CategoryId, HasOptions = true,
            Options =
            [
                new() { TemplateId = s.Color.TemplateId, TemplateValueIds = [black, white] },
                new() { TemplateId = s.Size.TemplateId, Values = ["XXL"] }
            ],
            Attributes = [new() { AttributeId = s.ScreenAttributeId, ValueString = "Cotton" }]
        };

        // Thiếu thông số bắt buộc / option khi sản phẩm đơn / thông số sai kiểu → không tạo gì
        var noAttr = Dto();
        noAttr.Attributes = [];
        var missing = await Assert.ThrowsAsync<BadRequestException>(() => Create(noAttr));
        Assert.Contains("Chất liệu mẫu", missing.Message);
        var simple = Dto();
        simple.HasOptions = false;
        simple.Price = 1;
        await Assert.ThrowsAsync<BadRequestException>(() => Create(simple));
        var wrongType = Dto();
        wrongType.Attributes = [new() { AttributeId = s.ScreenAttributeId, ValueInt = 3 }];
        await Assert.ThrowsAsync<BadRequestException>(() => Create(wrongType));
        await using (var db = app.CreateDbContext())
            Assert.False(await db.Set<ef.Product>().AnyAsync(x => x.ProductName == "Áo thun mẫu"));

        var product = await Create(Dto());
        var options = await app.RunAsync(sp => sp.GetRequiredService<IProductOptionService>().GetProductOptions(product.ProductID));
        var color = options.Single(x => x.Name == "Màu");
        var size = options.Single(x => x.Name == "Size");
        Assert.Equal(s.Color.TemplateId, color.TemplateId);
        Assert.Equal(["Đen", "Trắng"], color.Values.Select(x => x.Value));
        Assert.Equal(["S", "M", "L", "XXL"], size.Values.Select(x => x.Value));   // mọi giá trị mẫu + giá trị tự gõ

        await using (var db = app.CreateDbContext())
        {
            var values = await db.Set<OptionValue>().AsNoTracking().Where(x => x.ProductOptionID == size.ProductOptionID).ToListAsync();
            Assert.Equal(3, values.Count(x => x.OptionTemplateValueId != null));
            Assert.Null(values.Single(x => x.Value == "XXL").OptionTemplateValueId);
            Assert.Equal("Cotton", (await db.Set<ProductAttribute>().AsNoTracking().SingleAsync(x => x.ProductId == product.ProductID)).ValueString);
        }

        // Xóa mẫu: sản phẩm giữ bản sao, chỉ mất liên kết
        await app.RunAsync(sp => Templates(sp).DeleteAsync(s.Size.TemplateId));
        var after = (await app.RunAsync(sp => sp.GetRequiredService<IProductOptionService>().GetProductOptions(product.ProductID))).Single(x => x.Name == "Size");
        Assert.Null(after.TemplateId);
        Assert.Equal(4, after.Values.Count);
        Assert.Equal(["Màu"], (await app.RunAsync(sp => Templates(sp).GetCategoryTemplatesAsync(s.CategoryId))).Options.Select(x => x.Name));
    }

    [Fact]
    public async Task Variants_are_generated_for_every_new_combination()
    {
        var s = await SetupAsync();
        await using var app = s.App;
        var product = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto
        {
            ProductName = "Áo sinh variant", Description = "d", CategoryID = s.CategoryId, HasOptions = true,
            Options = [new() { TemplateId = s.Color.TemplateId }, new() { TemplateId = s.Size.TemplateId }],
            Attributes = [new() { AttributeId = s.ScreenAttributeId, ValueString = "Len" }]
        }));
        var options = await app.RunAsync(sp => sp.GetRequiredService<IProductOptionService>().GetProductOptions(product.ProductID));
        int Value(string option, string value) => options.Single(x => x.Name == option).Values.Single(x => x.Value == value).OptionValueID;
        var generator = (IServiceProvider sp) => sp.GetRequiredService<IVariantGeneratorService>();

        var first = await app.RunAsync(sp => generator(sp).GenerateAsync(product.ProductID, new GenerateVariantsDto
        {
            OptionValueIds = [Value("Màu", "Đen"), Value("Màu", "Trắng"), Value("Size", "S"), Value("Size", "M")],
            Price = 150_000, SkuPrefix = "ao", InitialStocks = [new() { WarehouseId = 1, Quantity = 2 }]
        }));
        Assert.Equal(4, first.Created.Count);
        Assert.Contains(first.Created, x => x.SKU == "AO-DEN-S");
        Assert.Contains(first.Created, x => x.SKU == "AO-TRANG-M");
        await using (var db = app.CreateDbContext())
            Assert.Equal(8, await db.Set<es.Stock>().Where(x => x.ProductVariants.ProductID == product.ProductID).SumAsync(x => x.OnHand));

        // Gọi lại với thêm "L": chỉ tạo tổ hợp mới
        var second = await app.RunAsync(sp => generator(sp).GenerateAsync(product.ProductID, new GenerateVariantsDto
        {
            OptionValueIds = [Value("Màu", "Đen"), Value("Màu", "Trắng"), Value("Size", "S"), Value("Size", "M"), Value("Size", "L")],
            Price = 150_000
        }));
        Assert.Equal((2, 4), (second.Created.Count, second.SkippedExisting));
        Assert.All(second.Created, x => Assert.StartsWith($"SP{product.ProductID}", x.SKU));

        var missing = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => generator(sp).GenerateAsync(product.ProductID,
            new GenerateVariantsDto { OptionValueIds = [Value("Màu", "Đen")], Price = 1 })));
        Assert.Contains("Size", missing.Message);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => generator(sp).GenerateAsync(1,
            new GenerateVariantsDto { OptionValueIds = [Value("Màu", "Đen")], Price = 1 })));   // giá trị của sản phẩm khác
    }

    // s15n (user duyệt 2026-10-22): đổi danh mục sản phẩm cũng phải có đủ thông số bắt buộc (cấp sản phẩm) của danh mục mới,
    // cùng luật như lúc tạo. Admin thêm thông số trước rồi đổi danh mục; giữ danh mục cũ thì không kiểm.
    [Fact]
    public async Task Moving_a_product_to_a_category_needs_its_required_attributes_first()
    {
        var s = await SetupAsync();
        await using var app = s.App;
        Task<ProductResponseDto> Update(int categoryId) => app.RunAsync(sp => sp.GetRequiredService<IProductService>().UpdateProduct(1,
            new UpdateProductDto { ProductName = "Sản phẩm 1", Description = "d", CategoryID = categoryId }));
        int oldCategory;
        await using (var db = app.CreateDbContext())
            oldCategory = (await db.Set<ef.Product>().AsNoTracking().SingleAsync(x => x.Id == 1)).CategoryID;

        await Update(oldCategory);   // không đổi danh mục: không kiểm thông số
        var missing = await Assert.ThrowsAsync<BadRequestException>(() => Update(s.CategoryId));
        Assert.Contains("Chất liệu mẫu", missing.Message);
        await using (var db = app.CreateDbContext())
            Assert.Equal(oldCategory, (await db.Set<ef.Product>().AsNoTracking().SingleAsync(x => x.Id == 1)).CategoryID);

        await app.RunAsync(sp => sp.GetRequiredService<IProductAttributeService>().CreateAsync(1,
            new CreateProductAttributeDto { AttributeId = s.ScreenAttributeId, ValueString = "Cotton" }));
        Assert.Equal(s.CategoryId, (await Update(s.CategoryId)).CategoryID);
    }

    // 2026-11-04: trước đây xóa được thông số bắt buộc khỏi sản phẩm (luật chỉ chạy khi tạo / đổi danh mục)
    [Fact]
    public async Task A_required_spec_cannot_be_removed_but_can_be_edited_and_optional_ones_removed()
    {
        var s = await SetupAsync();
        await using var app = s.App;
        IProductAttributeService Specs(IServiceProvider sp) => sp.GetRequiredService<IProductAttributeService>();
        var optional = await app.RunAsync(sp => sp.GetRequiredService<IAttributeService>().CreateAttributeAsync(new CreateAttributeDto { Name = "Xuất xứ mẫu", DataType = AttributeDataType.String }));
        var product = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto
        {
            ProductName = "Áo giữ thông số", Description = "d", CategoryID = s.CategoryId, Price = 1,
            Attributes = [new() { AttributeId = s.ScreenAttributeId, ValueString = "Cotton" }, new() { AttributeId = optional.AttributeId, ValueString = "VN" }]
        }));
        var specs = await app.RunAsync(sp => Specs(sp).GetByProductIdAsync(product.ProductID));
        var required = specs.Single(x => x.AttributeId == s.ScreenAttributeId);

        var refused = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Specs(sp).DeleteAsync(product.ProductID, required.ProductAttributeId)));
        Assert.Contains("Chất liệu mẫu", refused.Message);
        Assert.Equal("Lanh", (await app.RunAsync(sp => Specs(sp).UpdateAsync(product.ProductID, required.ProductAttributeId,
            new UpdateAttributeValueDto { ValueString = "Lanh" }))).ValueString);

        await app.RunAsync(sp => Specs(sp).DeleteAsync(product.ProductID, specs.Single(x => x.AttributeId == optional.AttributeId).ProductAttributeId));
        Assert.Equal([s.ScreenAttributeId], (await app.RunAsync(sp => Specs(sp).GetByProductIdAsync(product.ProductID))).Select(x => x.AttributeId));
    }

    // User 2026-11-05: thông số bắt buộc CẤP PHIÊN BẢN của danh mục cũng bắt buộc như cấp sản phẩm: mọi đường tạo phiên bản
    // (mặc định khi tạo sản phẩm, sinh tổ hợp, tạo lẻ) phải có; không xóa được (sửa thì được); đổi danh mục kiểm mọi phiên bản.
    [Fact]
    public async Task Required_variant_level_specs_are_enforced_on_every_variant_path()
    {
        var s = await SetupAsync();
        await using var app = s.App;
        var weight = await app.RunAsync(sp => sp.GetRequiredService<IAttributeService>().CreateAttributeAsync(new CreateAttributeDto { Name = "Khối lượng mẫu", DataType = AttributeDataType.Decimal }));
        await app.RunAsync(sp => Templates(sp).SetCategoryAttributesAsync(s.CategoryId,
        [
            new() { AttributeId = s.ScreenAttributeId, Level = AttributeLevel.Product, IsRequired = true },
            new() { AttributeId = weight.AttributeId, Level = AttributeLevel.Variant, IsRequired = true }
        ]));
        IProductService Products(IServiceProvider sp) => sp.GetRequiredService<IProductService>();
        IProductVariantSpecificationService VariantSpecs(IServiceProvider sp) => sp.GetRequiredService<IProductVariantSpecificationService>();
        List<CreateProductAttributeDto> Weight(decimal kg) => [new() { AttributeId = weight.AttributeId, ValueDecimal = kg }];
        List<CreateProductAttributeDto> Material = [new() { AttributeId = s.ScreenAttributeId, ValueString = "Len" }];
        async Task<int> VariantCount(int productId)
        {
            await using var db = app.CreateDbContext();
            return await db.Set<ProductVariants>().CountAsync(x => x.ProductID == productId);
        }

        // 1. Sản phẩm không tùy chọn: variant mặc định cần thông số phiên bản bắt buộc ngay khi tạo (lỗi → không có gì được lưu)
        var noSpec = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Products(sp).CreateProduct(new CreateProductDto
        {
            ProductName = "Áo thiếu khối lượng", Description = "d", CategoryID = s.CategoryId, Price = 100_000, Attributes = Material
        })));
        Assert.Contains("Khối lượng mẫu", noSpec.Message);
        await using (var db = app.CreateDbContext())
            Assert.False(await db.Set<ef.Product>().AnyAsync(x => x.ProductName == "Áo thiếu khối lượng"));
        var simple = await app.RunAsync(sp => Products(sp).CreateProduct(new CreateProductDto
        {
            ProductName = "Áo đủ khối lượng", Description = "d", CategoryID = s.CategoryId, Price = 100_000, Attributes = Material,
            VariantAttributes = Weight(0.3m)
        }));
        var defaultVariant = (await app.RunAsync(sp => sp.GetRequiredService<IProductVariantService>().GetByProductIdAsync(simple.ProductID))).Single();
        var saved = Assert.Single(await app.RunAsync(sp => VariantSpecs(sp).GetByProductVariantIdAsync(defaultVariant.ProductVariantID)));
        Assert.Equal(0.3m, saved.ValueDecimal);

        // 2. Sinh tổ hợp: thiếu → 400, sai kiểu → 400 và không tạo phiên bản nào; đủ → mọi phiên bản mới có thông số
        var product = await app.RunAsync(sp => Products(sp).CreateProduct(new CreateProductDto
        {
            ProductName = "Áo nhiều phiên bản", Description = "d", CategoryID = s.CategoryId, HasOptions = true,
            Options = [new() { TemplateId = s.Size.TemplateId }], Attributes = Material
        }));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Products(sp).CreateProduct(new CreateProductDto
        {
            ProductName = "Có tùy chọn mà gửi thông số phiên bản", Description = "d", CategoryID = s.CategoryId, HasOptions = true,
            Attributes = Material, VariantAttributes = Weight(1)
        })));
        var options = await app.RunAsync(sp => sp.GetRequiredService<IProductOptionService>().GetProductOptions(product.ProductID));
        var sizes = options.Single().Values.Select(x => x.OptionValueID).ToList();
        var generator = (IServiceProvider sp) => sp.GetRequiredService<IVariantGeneratorService>();
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => generator(sp).GenerateAsync(product.ProductID,
            new GenerateVariantsDto { OptionValueIds = sizes, Price = 1 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => generator(sp).GenerateAsync(product.ProductID,
            new GenerateVariantsDto { OptionValueIds = sizes, Price = 1, Attributes = [new() { AttributeId = weight.AttributeId, ValueString = "nặng" }] })));
        Assert.Equal(0, await VariantCount(product.ProductID));
        var generated = await app.RunAsync(sp => generator(sp).GenerateAsync(product.ProductID,
            new GenerateVariantsDto { OptionValueIds = sizes, Price = 1, Attributes = Weight(0.25m) }));
        Assert.Equal(3, generated.Created.Count);
        foreach (var variant in generated.Created)
            Assert.Equal(0.25m, Assert.Single(await app.RunAsync(sp => VariantSpecs(sp).GetByProductVariantIdAsync(variant.ProductVariantID))).ValueDecimal);

        // 3. Không xóa được thông số bắt buộc của phiên bản, sửa giá trị thì được
        var spec = (await app.RunAsync(sp => VariantSpecs(sp).GetByProductVariantIdAsync(generated.Created[0].ProductVariantID))).Single();
        var blocked = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => VariantSpecs(sp).DeleteAsync(spec.ProductVariantAttributeId)));
        Assert.Contains("Khối lượng mẫu", blocked.Message);
        Assert.Equal(0.28m, (await app.RunAsync(sp => VariantSpecs(sp).UpdateAsync(spec.ProductVariantAttributeId, new UpdateAttributeValueDto { ValueDecimal = 0.28m }))).ValueDecimal);

        // 4. Đổi danh mục: sản phẩm seed #1 đủ thông số sản phẩm nhưng phiên bản chưa có → 400 nêu phiên bản; thêm cho mọi phiên bản → đổi được
        await app.RunAsync(sp => sp.GetRequiredService<IProductAttributeService>().CreateAsync(1,
            new CreateProductAttributeDto { AttributeId = s.ScreenAttributeId, ValueString = "Cotton" }));
        Task<ProductResponseDto> Move() => app.RunAsync(sp => Products(sp).UpdateProduct(1,
            new UpdateProductDto { ProductName = "Sản phẩm 1", Description = "d", CategoryID = s.CategoryId }));
        var variantBlocked = await Assert.ThrowsAsync<BadRequestException>(Move);
        Assert.Contains("Khối lượng mẫu", variantBlocked.Message);
        foreach (var variant in await app.RunAsync(sp => sp.GetRequiredService<IProductVariantService>().GetByProductIdAsync(1)))
            await app.RunAsync(sp => VariantSpecs(sp).CreateAsync(variant.ProductVariantID,
                new CreateProductVariantSpecificationDto { SpecificationId = weight.AttributeId, ValueDecimal = 0.5m }));
        Assert.Equal(s.CategoryId, (await Move()).CategoryID);
    }
}
