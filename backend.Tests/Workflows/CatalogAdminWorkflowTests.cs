using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// CRUD admin của catalog (s15d, coverage Catalogs 53 %): brand, category, option / option value, variant
// (sửa thay option value, giữ số đã bán), thông số variant (đúng kiểu, chỉ lưu ô đúng kiểu), packaging spec.
// Dữ liệu tạo qua service thật trên harness; xóa bản ghi đang được dùng → 409.
public class CatalogAdminWorkflowTests
{
    private static AppHarness NewApp()
    {
        var app = new AppHarness();
        app.ActAs(1, "Admin");
        return app;
    }

    private static Task<T> Svc<TService, T>(AppHarness app, Func<TService, Task<T>> call) where TService : notnull =>
        app.RunAsync(sp => call(sp.GetRequiredService<TService>()));

    private static Task Svc<TService>(AppHarness app, Func<TService, Task> call) where TService : notnull =>
        app.RunAsync(sp => call(sp.GetRequiredService<TService>()));

    private sealed record Catalog(int ProductId, int OptionId, int Black, int White, int VariantId);

    // Sản phẩm mới + option "Màu" (Đen, Trắng) + 1 variant màu Đen
    private static async Task<Catalog> ProductWithVariantAsync(AppHarness app, string sku = "CAT-BLK")
    {
        var product = await Svc<IProductService, ProductResponseDto>(app, s => s.CreateProduct(new CreateProductDto { ProductName = "SP " + sku, Description = "d", CategoryID = 1, HasOptions = true }));
        var option = await Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.CreateProductOption(product.ProductID, new CreateProductOptionDto { Name = "Màu" }));
        var black = await Svc<IOptionValueService, OptionValueResponseDto>(app, s => s.CreateAsync(option.ProductOptionID, new CreateOptionValueDto { ProductOptionID = option.ProductOptionID, Value = "Đen" }));
        var white = await Svc<IOptionValueService, OptionValueResponseDto>(app, s => s.CreateAsync(option.ProductOptionID, new CreateOptionValueDto { ProductOptionID = option.ProductOptionID, Value = "Trắng" }));
        var variant = await Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.CreateAsync(product.ProductID,
            new CreateProductVariantDto { SKU = sku, Price = 100000, OptionValueIDs = [black.OptionValueID] }));
        return new Catalog(product.ProductID, option.ProductOptionID, black.OptionValueID, white.OptionValueID, variant.ProductVariantID);
    }

    [Fact]
    public async Task Customers_see_only_active_variants_while_admin_sees_all_with_status()
    {
        await using var app = NewApp();
        var catalog = await ProductWithVariantAsync(app, "VIS-BLK");
        var white = await Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.CreateAsync(catalog.ProductId,
            new CreateProductVariantDto { SKU = "VIS-WHT", Price = 110000, OptionValueIDs = [catalog.White] }));
        await Svc<IProductVariantService>(app, s => s.SetActiveAsync(white.ProductVariantID, false));

        var forAdmin = await Svc<IProductVariantService, List<GetProductVariantResponseDto>>(app, s => s.GetByProductIdAsync(catalog.ProductId));
        Assert.Equal(2, forAdmin.Count);
        Assert.False(forAdmin.Single(x => x.ProductVariantID == white.ProductVariantID).IsActive);

        app.ActAs(2, "Customer");
        var forCustomer = await Svc<IProductVariantService, List<GetProductVariantResponseDto>>(app, s => s.GetByProductIdAsync(catalog.ProductId));
        Assert.Equal([catalog.VariantId], forCustomer.Select(x => x.ProductVariantID));

        // Sản phẩm ngừng bán: khách nhận 404 như GET api/Product/{id}
        app.ActAs(1, "Admin");
        await Svc<IProductService>(app, s => s.SetProductActiveAsync(catalog.ProductId, false));
        app.ActAs(2, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => Svc<IProductVariantService, List<GetProductVariantResponseDto>>(app, s => s.GetByProductIdAsync(catalog.ProductId)));
    }

    [Fact]
    public async Task Brand_crud_search_duplicates_and_delete_in_use()
    {
        await using var app = NewApp();
        var brand = await Svc<IBrandService, BrandResponseDto>(app, s => s.CreateBrandAsync(new CreateBrandDto { Name = "Hãng Test", Description = "mô tả" }));
        await Assert.ThrowsAsync<ConflictException>(() => Svc<IBrandService, BrandResponseDto>(app, s => s.CreateBrandAsync(new CreateBrandDto { Name = "Hãng Test" })));

        var other = await Svc<IBrandService, BrandResponseDto>(app, s => s.CreateBrandAsync(new CreateBrandDto { Name = "Hãng Khác" }));
        await Assert.ThrowsAsync<ConflictException>(() => Svc<IBrandService, BrandResponseDto>(app, s => s.UpdateBrandAsync(other.Id, new UpdateBrandDto { Name = "Hãng Test" })));
        var renamed = await Svc<IBrandService, BrandResponseDto>(app, s => s.UpdateBrandAsync(brand.Id, new UpdateBrandDto { Name = "Hãng Test", WebsiteUrl = "https://example.com" }));
        Assert.Equal("https://example.com", renamed.WebsiteUrl);

        var found = await Svc<IBrandService, PagedResult<BrandResponseDto>>(app, s => s.GetAllBrands(new QueryBrandDto { Search = "Test" }));
        Assert.Contains(found.Items, x => x.Id == brand.Id);
        Assert.DoesNotContain(found.Items, x => x.Id == other.Id);

        // Có sản phẩm → không xóa được; số sản phẩm trong chi tiết
        await Svc<IProductService, ProductResponseDto>(app, s => s.CreateProduct(new CreateProductDto { ProductName = "SP hãng", Description = "d", CategoryID = 1, BrandId = brand.Id, HasOptions = true }));
        Assert.Equal(1, (await Svc<IBrandService, BrandResponseDto>(app, s => s.GetBrandByIdAsync(brand.Id))).ProductCount);
        // Danh sách thương hiệu (màn quản trị) đếm giống chi tiết
        var listed = await Svc<IBrandService, PagedResult<BrandResponseDto>>(app, s => s.GetAllBrands(new QueryBrandDto { Search = "Test" }));
        Assert.Equal(1, listed.Items.Single(x => x.Id == brand.Id).ProductCount);
        await Assert.ThrowsAsync<ConflictException>(() => Svc<IBrandService>(app, s => s.DeleteBrandAsync(brand.Id)));

        await Svc<IBrandService>(app, s => s.DeleteBrandAsync(other.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => Svc<IBrandService, BrandResponseDto>(app, s => s.GetBrandByIdAsync(other.Id)));
    }

    [Fact]
    public async Task Category_names_are_unique_on_create_and_rename_and_in_use_categories_are_kept()
    {
        await using var app = NewApp();
        var a = await Svc<ICategoryService, CategoryResponseDto>(app, s => s.CreateCategory(new CreateCategoryDto { CategoryName = "Danh mục A", CategoryDescription = "a" }));
        var b = await Svc<ICategoryService, CategoryResponseDto>(app, s => s.CreateCategory(new CreateCategoryDto { CategoryName = "Danh mục B", CategoryDescription = "b" }));
        await Assert.ThrowsAsync<ConflictException>(() => Svc<ICategoryService, CategoryResponseDto>(app, s => s.CreateCategory(new CreateCategoryDto { CategoryName = " Danh mục A ", CategoryDescription = "x" })));

        await Assert.ThrowsAsync<ConflictException>(() => Svc<ICategoryService, CategoryResponseDto>(app, s => s.UpdateCategory(b.CategoryID, new UpdateCategoryDto { CategoryName = "Danh mục A" })));
        var same = await Svc<ICategoryService, CategoryResponseDto>(app, s => s.UpdateCategory(a.CategoryID, new UpdateCategoryDto { CategoryName = "Danh mục A", CategoryDescription = "mới" }));
        Assert.Equal("mới", same.CategoryDescription);

        await Assert.ThrowsAsync<ConflictException>(() => Svc<ICategoryService>(app, s => s.DeleteCategoryById(1)));   // seed: có sản phẩm
        await Svc<ICategoryService>(app, s => s.DeleteCategoryById(b.CategoryID));
        await Assert.ThrowsAsync<NotFoundException>(() => Svc<ICategoryService, CategoryResponseDto>(app, s => s.GetCategoryById(b.CategoryID)));
        Assert.Contains(await Svc<ICategoryService, List<CategoryResponseDto>>(app, s => s.GetAllCategories()), x => x.CategoryID == a.CategoryID);
    }

    [Fact]
    public async Task Options_and_values_rename_detect_duplicates_and_values_in_use_are_kept()
    {
        await using var app = NewApp();
        var c = await ProductWithVariantAsync(app);

        // Gửi lại đúng tên của chính nó không phải trùng
        var renamed = await Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.UpdateProductOption(c.OptionId, new UpdateProductOptionDto { Name = "Màu" }));
        Assert.Equal("Màu", renamed.Name);
        // Sản phẩm đã có variant: option mới phải kèm giá trị cho các variant hiện có (s15e O1)
        await Assert.ThrowsAsync<BadRequestException>(() => Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.CreateProductOption(c.ProductId, new CreateProductOptionDto { Name = "Size" })));
        var size = await Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.CreateProductOption(c.ProductId, new CreateProductOptionDto { Name = "Size", ValueForExistingVariants = "Free size" }));
        await Assert.ThrowsAsync<BadRequestException>(() => Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.UpdateProductOption(size.ProductOptionID, new UpdateProductOptionDto { Name = "Màu" })));
        await Assert.ThrowsAsync<BadRequestException>(() => Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.CreateProductOption(c.ProductId, new CreateProductOptionDto { Name = "Size" })));
        Assert.Equal(2, (await Svc<IProductOptionService, List<ProductOptionResponseDto>>(app, s => s.GetProductOptions(c.ProductId))).Count);

        // Option value
        await Assert.ThrowsAsync<BadRequestException>(() => Svc<IOptionValueService, OptionValueResponseDto>(app, s => s.CreateAsync(c.OptionId, new CreateOptionValueDto { ProductOptionID = c.OptionId, Value = "Đen" })));
        await Assert.ThrowsAsync<BadRequestException>(() => Svc<IOptionValueService, OptionValueResponseDto>(app, s => s.UpdateAsync(c.White, new UpdateOptionValueDto { Value = "Đen" })));
        var navy = await Svc<IOptionValueService, OptionValueResponseDto>(app, s => s.UpdateAsync(c.White, new UpdateOptionValueDto { Value = "Xanh" }));
        Assert.Equal("Xanh", (await Svc<IOptionValueService, OptionValueResponseDto>(app, s => s.GetByIdAsync(navy.OptionValueID))).Value);
        Assert.Equal(2, (await Svc<IOptionValueService, List<OptionValueResponseDto>>(app, s => s.GetByProductOptionIdAsync(c.OptionId))).Count);
        await Assert.ThrowsAsync<NotFoundException>(() => Svc<IOptionValueService, List<OptionValueResponseDto>>(app, s => s.GetByProductOptionIdAsync(999999)));

        // "Đen" đang được variant dùng → 409; "Xanh" chưa dùng → xóa được
        await Assert.ThrowsAsync<ConflictException>(() => Svc<IOptionValueService>(app, s => s.DeleteAsync(c.Black)));
        await Svc<IOptionValueService>(app, s => s.DeleteAsync(navy.OptionValueID));
        await Assert.ThrowsAsync<NotFoundException>(() => Svc<IOptionValueService, OptionValueResponseDto>(app, s => s.GetByIdAsync(navy.OptionValueID)));

        // Bỏ option "Size": variant duy nhất vẫn không trùng → được, variant giữ "Đen"
        await Svc<IProductOptionService>(app, s => s.DeleteProductOption(size.ProductOptionID));
        await using var db = app.CreateDbContext();
        Assert.Equal([c.Black], await db.Set<ProductVariantValue>().Where(x => x.ProductVariantID == c.VariantId).Select(x => x.OptionValueID).ToListAsync());
    }

    [Fact]
    public async Task Variant_update_replaces_option_values_and_validates()
    {
        await using var app = NewApp();
        var c = await ProductWithVariantAsync(app);
        var foreign = await ProductWithVariantAsync(app, "CAT-OTHER");

        var updated = await Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.UpdateAsync(c.VariantId,
            new UpdateProductVariantDto { SKU = "CAT-WHT", Price = 120000, OptionValueIDs = [c.White] }));
        Assert.Equal("CAT-WHT", updated.SKU);

        await using (var db = app.CreateDbContext())
        {
            var row = await db.Set<ProductVariants>().AsNoTracking().Include(x => x.ProductVariantValues).SingleAsync(x => x.Id == c.VariantId);
            Assert.Equal(0, row.SoldQuantity);   // số đã bán do kho đếm, admin không nhập/sửa
            Assert.Equal(120000, row.Price);
            Assert.Equal(c.White, Assert.Single(row.ProductVariantValues).OptionValueID);
            Assert.Equal(1, await db.Set<ProductVariantValue>().CountAsync(x => x.ProductVariantID == c.VariantId));   // không mồ côi
        }

        var detail = await Svc<IProductVariantService, GetProductVariantOptionValueResponseDto>(app, s => s.GetProductVariantDetailByProductId(c.VariantId));
        Assert.Equal("Trắng", Assert.Single(detail.OptionValues).OptionValueName);
        Assert.Equal("Màu", detail.OptionValues[0].OptionName);
        await using (var db = app.CreateDbContext())   // s15n: optionId được điền (trước luôn 0)
            Assert.Equal((await db.Set<OptionValue>().AsNoTracking().SingleAsync(x => x.Id == c.White)).ProductOptionID, detail.OptionValues[0].OptionId);
        Assert.Equal(0, detail.TotalAvailableQuantity);   // chưa nhập kho: 0, không phải 404
        Assert.Equal([c.White], Assert.Single(await Svc<IProductVariantService, List<GetProductVariantResponseDto>>(app, s => s.GetByProductIdAsync(c.ProductId))).OptionValues);

        UpdateProductVariantDto Dto(params int[] values) => new() { SKU = "CAT-WHT", Price = 1, OptionValueIDs = values.ToList() };
        await Assert.ThrowsAsync<BadRequestException>(() => Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.UpdateAsync(c.VariantId, Dto(foreign.Black))));     // value của sản phẩm khác
        await Assert.ThrowsAsync<BadRequestException>(() => Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.UpdateAsync(c.VariantId, Dto(c.Black, c.White)))); // 2 value cùng option
        await Assert.ThrowsAsync<BadRequestException>(() => Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.UpdateAsync(c.VariantId, Dto(999999))));
        await Assert.ThrowsAsync<BadRequestException>(() => Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.UpdateAsync(c.VariantId,
            new UpdateProductVariantDto { SKU = "CAT-OTHER", Price = 1, OptionValueIDs = [c.White] })));   // SKU của variant khác
        await Assert.ThrowsAsync<NotFoundException>(() => Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.UpdateAsync(999999, Dto(c.White))));

        // Variant mới chưa có lịch sử → xóa được; variant seed có tồn kho/đơn → 409
        await Svc<IProductVariantService>(app, s => s.DeleteAsync(c.VariantId));
        await Assert.ThrowsAsync<NotFoundException>(() => Svc<IProductVariantService, GetProductVariantOptionValueResponseDto>(app, s => s.GetProductVariantDetailByProductId(c.VariantId)));
        await Assert.ThrowsAsync<ConflictException>(() => Svc<IProductVariantService>(app, s => s.DeleteAsync(1)));
    }

    [Fact]
    public async Task Product_without_history_is_deleted_with_its_options_and_one_with_orders_is_kept()
    {
        await using var app = NewApp();
        var product = await Svc<IProductService, ProductResponseDto>(app, s => s.CreateProduct(new CreateProductDto { ProductName = "SP xóa", Description = "d", CategoryID = 1, HasOptions = true }));
        var option = await Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.CreateProductOption(product.ProductID, new CreateProductOptionDto { Name = "Màu" }));
        await Svc<IOptionValueService, OptionValueResponseDto>(app, s => s.CreateAsync(option.ProductOptionID, new CreateOptionValueDto { ProductOptionID = option.ProductOptionID, Value = "Đỏ" }));

        await Svc<IProductService>(app, s => s.DeleteProductById(product.ProductID));
        await using (var db = app.CreateDbContext())
        {
            Assert.False(await db.Set<ef.Product>().AnyAsync(x => x.Id == product.ProductID));
            Assert.False(await db.Set<ProductOptions>().AnyAsync(x => x.ProductID == product.ProductID));
        }

        await Assert.ThrowsAsync<ConflictException>(() => Svc<IProductService>(app, s => s.DeleteProductById(1)));   // seed: có variant/tồn kho

        // Sản phẩm đơn: variant mặc định chưa có lịch sử bị xóa kèm; đã nhập tồn → 409
        var simple = await Svc<IProductService, ProductResponseDto>(app, s => s.CreateProduct(new CreateProductDto { ProductName = "SP đơn xóa", Description = "d", CategoryID = 1, Price = 1000 }));
        await Svc<IProductService>(app, s => s.DeleteProductById(simple.ProductID));
        await using (var db = app.CreateDbContext())
            Assert.False(await db.Set<ProductVariants>().AnyAsync(x => x.Id == simple.DefaultVariantId));
        var stocked = await Svc<IProductService, ProductResponseDto>(app, s => s.CreateProduct(new CreateProductDto
            { ProductName = "SP đơn có hàng", Description = "d", CategoryID = 1, Price = 1000, InitialStocks = [new() { WarehouseId = 1, Quantity = 1 }] }));
        await Assert.ThrowsAsync<ConflictException>(() => Svc<IProductService>(app, s => s.DeleteProductById(stocked.ProductID)));
    }

    private static async Task<es.Stock?> StockRowAsync(AppHarness app, int variantId, int warehouseId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<es.Stock>().AsNoTracking().SingleOrDefaultAsync(x => x.ProductVariantID == variantId && x.WarehouseID == warehouseId);
    }

    [Fact]
    public async Task Product_without_options_is_created_with_a_default_variant_and_initial_stock_in_one_transaction()
    {
        await using var app = NewApp();
        Task<ProductResponseDto> Create(CreateProductDto dto) => Svc<IProductService, ProductResponseDto>(app, s => s.CreateProduct(dto));

        var created = await Create(new CreateProductDto
        {
            ProductName = "Ốp lưng", Description = "d", CategoryID = 1, Price = 250_000,
            InitialStocks = [new() { WarehouseId = 1, Quantity = 7 }, new() { WarehouseId = 2, Quantity = 0 }]
        });
        var variantId = Assert.IsType<int>(created.DefaultVariantId);
        Assert.Equal(250_000, created.MinPrice);

        await using (var db = app.CreateDbContext())
        {
            var variant = await db.Set<ProductVariants>().AsNoTracking().Include(x => x.ProductVariantValues).SingleAsync(x => x.Id == variantId);
            Assert.Equal($"SP{created.ProductID}", variant.SKU);   // SKU tự sinh
            Assert.Empty(variant.ProductVariantValues);
            Assert.True(variant.IsActive);
            Assert.Equal(1, await db.Set<InventoryTransaction>().CountAsync(x => x.Stock.ProductVariantID == variantId && x.Type == InventoryTransactionType.Received));
        }
        Assert.Equal(7, (await StockRowAsync(app, variantId, 1))!.OnHand);
        Assert.Null(await StockRowAsync(app, variantId, 2));   // 0 = không tạo dòng tồn
        Assert.Equal(7, (await Svc<IProductVariantService, GetProductVariantOptionValueResponseDto>(app, s => s.GetProductVariantDetailByProductId(variantId))).TotalAvailableQuantity);

        // Khách thấy sản phẩm còn hàng
        app.ActAs(3, "Customer");
        var list = await Svc<IProductService, PagedResult<ProductResponseDto>>(app, s => s.GetProductsAsync(new ProductQueryDto { PageSize = 100 }));
        Assert.True(Assert.Single(list.Items, x => x.ProductID == created.ProductID).onStock);
        app.ActAs(1, "Admin");

        // Một sản phẩm không tùy chọn chỉ có 1 variant mặc định
        await Assert.ThrowsAsync<ConflictException>(() => Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.CreateAsync(created.ProductID,
            new CreateProductVariantDto { Price = 1 })));
    }

    [Theory]
    [InlineData(false, null, 0, 0, null)]     // thiếu giá
    [InlineData(true, 1000, 0, 0, null)]      // có tùy chọn mà gửi giá
    [InlineData(false, 1000, -1, 0, null)]    // tồn âm
    [InlineData(false, 1000, 3, 1, null)]     // trùng kho
    [InlineData(false, 1000, 3, 0, "IP15-BLK-128")]   // SKU của variant khác (seed)
    public async Task Invalid_product_creation_leaves_nothing_behind(bool hasOptions, int? price, int quantity, int duplicateWarehouse, string? sku)
    {
        await using var app = NewApp();
        var stocks = new List<InitialStockDto> { new() { WarehouseId = 1, Quantity = quantity } };
        if (duplicateWarehouse > 0)
            stocks.Add(new() { WarehouseId = duplicateWarehouse, Quantity = 1 });

        await Assert.ThrowsAsync<BadRequestException>(() => Svc<IProductService, ProductResponseDto>(app, s => s.CreateProduct(new CreateProductDto
        {
            ProductName = "Không được tạo", Description = "d", CategoryID = 1, HasOptions = hasOptions, Price = price, Sku = sku,
            InitialStocks = quantity == 0 && duplicateWarehouse == 0 ? [] : stocks
        })));

        await using var db = app.CreateDbContext();
        Assert.False(await db.Set<ef.Product>().AnyAsync(x => x.ProductName == "Không được tạo"));
    }

    [Fact]
    public async Task Unknown_warehouse_in_initial_stock_rolls_back_the_product_and_its_variant()
    {
        await using var app = NewApp();
        await Assert.ThrowsAsync<NotFoundException>(() => Svc<IProductService, ProductResponseDto>(app, s => s.CreateProduct(new CreateProductDto
        {
            ProductName = "Kho lạ", Description = "d", CategoryID = 1, Price = 1000, Sku = "KHO-LA",
            InitialStocks = [new() { WarehouseId = 999999, Quantity = 2 }]
        })));

        await using var db = app.CreateDbContext();
        Assert.False(await db.Set<ef.Product>().AnyAsync(x => x.ProductName == "Kho lạ"));
        Assert.False(await db.Set<ProductVariants>().AnyAsync(x => x.SKU == "KHO-LA"));
    }

    [Fact]
    public async Task Variants_pick_one_value_per_option_and_combinations_are_unique()
    {
        await using var app = NewApp();
        var product = await Svc<IProductService, ProductResponseDto>(app, s => s.CreateProduct(new CreateProductDto { ProductName = "Áo", Description = "d", CategoryID = 1, HasOptions = true }));
        Assert.Null(product.DefaultVariantId);

        async Task<int> Value(int optionId, string value) =>
            (await Svc<IOptionValueService, OptionValueResponseDto>(app, s => s.CreateAsync(optionId, new CreateOptionValueDto { ProductOptionID = optionId, Value = value }))).OptionValueID;
        var color = await Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.CreateProductOption(product.ProductID, new CreateProductOptionDto { Name = "Màu" }));
        var size = await Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.CreateProductOption(product.ProductID, new CreateProductOptionDto { Name = "Size" }));
        var black = await Value(color.ProductOptionID, "Đen");
        var white = await Value(color.ProductOptionID, "Trắng");
        var m = await Value(size.ProductOptionID, "M");

        Task<GetProductVariantResponseDto> Create(params int[] values) => Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.CreateAsync(product.ProductID,
            new CreateProductVariantDto { Price = 150_000, OptionValueIDs = values.ToList(), InitialStocks = [new() { WarehouseId = 1, Quantity = 4 }] }));

        var missing = await Assert.ThrowsAsync<BadRequestException>(() => Create(black));
        Assert.Contains("Size", missing.Message);
        await Assert.ThrowsAsync<BadRequestException>(() => Create());                   // có tùy chọn → không có variant mặc định
        await Assert.ThrowsAsync<BadRequestException>(() => Create(black, white, m));    // 2 giá trị cùng option

        var blackM = await Create(black, m);
        Assert.Equal($"SP{product.ProductID}", blackM.SKU);
        Assert.Equal(4, (await StockRowAsync(app, blackM.ProductVariantID, 1))!.OnHand);
        await Assert.ThrowsAsync<ConflictException>(() => Create(m, black));             // cùng tổ hợp, khác thứ tự
        var whiteM = await Create(white, m);
        Assert.Equal($"SP{product.ProductID}-2", whiteM.SKU);

        // Sửa sang tổ hợp của variant khác → 409; giữ tổ hợp của chính nó được
        await Assert.ThrowsAsync<ConflictException>(() => Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.UpdateAsync(whiteM.ProductVariantID,
            new UpdateProductVariantDto { SKU = whiteM.SKU, Price = 1, OptionValueIDs = [black, m] })));
        await Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.UpdateAsync(whiteM.ProductVariantID,
            new UpdateProductVariantDto { SKU = whiteM.SKU, Price = 160_000, OptionValueIDs = [white, m] }));
    }

    // s15e O1 (user duyệt 5.3): thêm option = gán giá trị cho variant hiện có; variant mặc định thành variant có option,
    // giữ Id / SKU / tồn; sau đó thêm variant theo tổ hợp bình thường
    [Fact]
    public async Task Adding_an_option_to_a_simple_product_turns_the_default_variant_into_its_first_value()
    {
        await using var app = NewApp();
        var product = await Svc<IProductService, ProductResponseDto>(app, s => s.CreateProduct(new CreateProductDto
            { ProductName = "Bình nước", Description = "d", CategoryID = 1, Price = 90_000, Sku = "BINH", InitialStocks = [new() { WarehouseId = 1, Quantity = 6 }] }));
        var defaultId = product.DefaultVariantId!.Value;

        var option = await Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.CreateProductOption(product.ProductID,
            new CreateProductOptionDto { Name = "Dung tích", Values = ["500ml", "1L"], ValueForExistingVariants = "1L" }));
        Assert.Equal(["500ml", "1L"], option.Values.Select(x => x.Value));   // thứ tự gửi lên
        var oneLiter = option.Values.Single(x => x.Value == "1L").OptionValueID;
        var half = option.Values.Single(x => x.Value == "500ml").OptionValueID;

        await using (var db = app.CreateDbContext())
        {
            var variant = await db.Set<ProductVariants>().AsNoTracking().Include(x => x.ProductVariantValues).SingleAsync(x => x.Id == defaultId);
            Assert.Equal(("BINH", oneLiter), (variant.SKU, Assert.Single(variant.ProductVariantValues).OptionValueID));
            Assert.Equal(6, await db.Set<es.Stock>().Where(x => x.ProductVariantID == defaultId).SumAsync(x => x.OnHand));
        }

        // Không cần ngừng bán variant cũ nữa
        var small = await Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.CreateAsync(product.ProductID,
            new CreateProductVariantDto { Price = 60_000, OptionValueIDs = [half] }));
        await Assert.ThrowsAsync<ConflictException>(() => Svc<IProductVariantService, GetProductVariantResponseDto>(app, s => s.CreateAsync(product.ProductID,
            new CreateProductVariantDto { Price = 1, OptionValueIDs = [oneLiter] })));

        // Option thứ 2: mọi variant nhận cùng 1 giá trị → vẫn đủ option, vẫn khác nhau
        var lid = await Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.CreateProductOption(product.ProductID,
            new CreateProductOptionDto { Name = "Nắp", ValueForExistingVariants = "Nắp bật" }));
        Assert.Equal(1, lid.SortOrder);
        await using (var db = app.CreateDbContext())
            Assert.All(await db.Set<ProductVariants>().AsNoTracking().Include(x => x.ProductVariantValues).Where(x => x.ProductID == product.ProductID).ToListAsync(),
                v => Assert.Equal(2, v.ProductVariantValues.Count));

        // Bỏ "Dung tích" làm 2 variant trùng (chỉ còn "Nắp bật") → 409; bỏ "Nắp" được
        await Assert.ThrowsAsync<ConflictException>(() => Svc<IProductOptionService>(app, s => s.DeleteProductOption(option.ProductOptionID)));
        await Svc<IProductOptionService>(app, s => s.DeleteProductOption(lid.ProductOptionID));
        var options = await Svc<IProductOptionService, List<ProductOptionResponseDto>>(app, s => s.GetProductOptions(product.ProductID));
        Assert.Equal("Dung tích", Assert.Single(options).Name);
        Assert.Equal(2, options[0].Values.Count);
        Assert.True(small.ProductVariantID > 0);
    }

    [Fact]
    public async Task Removing_the_only_option_of_a_single_variant_product_makes_it_simple_again_and_sort_order_is_kept()
    {
        await using var app = NewApp();
        var c = await ProductWithVariantAsync(app, "CAT-ONE");
        var size = await Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.CreateProductOption(c.ProductId,
            new CreateProductOptionDto { Name = "Size", Values = ["S", "M", "L"], ValueForExistingVariants = "M" }));
        Assert.Equal(["S", "M", "L"], size.Values.Select(x => x.Value));

        // Đổi thứ tự: Size lên trước Màu, "L" lên đầu
        await Svc<IProductOptionService, ProductOptionResponseDto>(app, s => s.UpdateProductOption(size.ProductOptionID, new UpdateProductOptionDto { Name = "Size", SortOrder = -1 }));
        await Svc<IOptionValueService, OptionValueResponseDto>(app, s => s.UpdateAsync(size.Values.Single(x => x.Value == "L").OptionValueID, new UpdateOptionValueDto { Value = "L", SortOrder = -1 }));
        var options = await Svc<IProductOptionService, List<ProductOptionResponseDto>>(app, s => s.GetProductOptions(c.ProductId));
        Assert.Equal(["Size", "Màu"], options.Select(x => x.Name));
        Assert.Equal("L", options[0].Values[0].Value);
        var detail = await Svc<IProductVariantService, GetProductVariantOptionValueResponseDto>(app, s => s.GetProductVariantDetailByProductId(c.VariantId));
        Assert.Equal(["Size", "Màu"], detail.OptionValues.Select(x => x.OptionName));

        // Bỏ cả 2 option → variant duy nhất thành variant mặc định
        await Svc<IProductOptionService>(app, s => s.DeleteProductOption(size.ProductOptionID));
        await Svc<IProductOptionService>(app, s => s.DeleteProductOption(c.OptionId));
        await using var db = app.CreateDbContext();
        Assert.False(await db.Set<ProductVariantValue>().AnyAsync(x => x.ProductVariantID == c.VariantId));
        Assert.False(await db.Set<ProductOptions>().AnyAsync(x => x.ProductID == c.ProductId));
        await Assert.ThrowsAsync<NotFoundException>(() => Svc<IProductOptionService>(app, s => s.DeleteProductOption(999999)));
    }

    [Theory]
    [InlineData(new[] { 1, 10 }, new[] { 2, 10 }, new[] { 1, 2 }, false)]   // bỏ Màu (1,2): còn 10 / 10 → trùng
    [InlineData(new[] { 1, 10 }, new[] { 2, 10 }, new[] { 10 }, true)]      // bỏ Size (10): còn 1 / 2
    [InlineData(new[] { 1 }, new int[0], new[] { 1 }, false)]               // 2 variant cùng rỗng
    public void Option_removal_keeps_combinations_unique(int[] a, int[] b, int[] removed, bool allowed)
    {
        Assert.Equal(allowed, VariantOptionRules.CanRemoveOption([a, b], removed.ToHashSet()));
    }

    [Fact]
    public async Task Variant_specification_requires_the_attribute_type_and_stores_only_that_value()
    {
        await using var app = NewApp();
        var weight = await Svc<IAttributeService, AttributeResponseDto>(app, s => s.CreateAttributeAsync(new CreateAttributeDto { Name = "Khối lượng", Unit = "g", DataType = AttributeDataType.Decimal }));
        var color = await Svc<IAttributeService, AttributeResponseDto>(app, s => s.CreateAttributeAsync(new CreateAttributeDto { Name = "Chất liệu", DataType = AttributeDataType.String }));
        IProductVariantSpecificationService Specs(IServiceProvider sp) => sp.GetRequiredService<IProductVariantSpecificationService>();

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Specs(sp).CreateAsync(1, new CreateProductVariantSpecificationDto { SpecificationId = weight.AttributeId, ValueString = "nặng" })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Specs(sp).CreateAsync(1, new CreateProductVariantSpecificationDto { SpecificationId = color.AttributeId, ValueString = "  " })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Specs(sp).CreateAsync(1, new CreateProductVariantSpecificationDto { SpecificationId = 999999, ValueInt = 1 })));

        var spec = await app.RunAsync(sp => Specs(sp).CreateAsync(1, new CreateProductVariantSpecificationDto { SpecificationId = weight.AttributeId, ValueDecimal = 171.5m, ValueString = "thừa", ValueInt = 9 }));
        Assert.Equal(171.5m, spec.ValueDecimal);
        Assert.Null(spec.ValueString);   // ô không đúng kiểu không được lưu
        Assert.Null(spec.ValueInt);
        Assert.Equal("g", spec.Unit);

        var text = await app.RunAsync(sp => Specs(sp).CreateAsync(1, new CreateProductVariantSpecificationDto { SpecificationId = color.AttributeId, ValueString = " Nhôm " }));
        Assert.Equal("Nhôm", text.ValueString);
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Specs(sp).CreateAsync(1, new CreateProductVariantSpecificationDto { SpecificationId = weight.AttributeId, ValueDecimal = 1 })));

        var read = await app.RunAsync(sp => Specs(sp).GetByIdAsync(spec.ProductVariantAttributeId));
        Assert.Equal("Khối lượng", read.AttributeName);
        Assert.Equal(2, (await app.RunAsync(sp => Specs(sp).GetByProductVariantIdAsync(1))).Count);

        await app.RunAsync(sp => Specs(sp).DeleteAsync(spec.ProductVariantAttributeId));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Specs(sp).GetByIdAsync(spec.ProductVariantAttributeId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Specs(sp).DeleteAsync(spec.ProductVariantAttributeId)));
    }

    [Fact]
    public async Task Packaging_spec_create_keeps_description_rejects_duplicates_and_updates()
    {
        await using var app = NewApp();
        var c = await ProductWithVariantAsync(app);
        IPackagingSpecService Specs(IServiceProvider sp) => sp.GetRequiredService<IPackagingSpecService>();

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Specs(sp).CreateProductVariantPackagingSpec(c.VariantId,
            new CreatePackagingSpecDto { Weight = 0, Width = 10, Length = 10, Height = 5 })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Specs(sp).CreateProductVariantPackagingSpec(999999,
            new CreatePackagingSpecDto { Weight = 100, Width = 10, Length = 10, Height = 5 })));

        await app.RunAsync(sp => Specs(sp).CreateProductVariantPackagingSpec(c.VariantId,
            new CreatePackagingSpecDto { Weight = 300, Width = 10, Length = 20, Height = 5, Description = "hộp giấy" }));
        var variantSpec = await app.RunAsync(sp => Specs(sp).GetProductVariantPackagingSpecsAsync(c.VariantId));
        Assert.Equal("hộp giấy", variantSpec.Description);
        Assert.Equal(300, variantSpec.Weight);
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Specs(sp).CreateProductVariantPackagingSpec(c.VariantId,
            new CreatePackagingSpecDto { Weight = 1, Width = 1, Length = 1, Height = 1 })));

        // Spec cấp sản phẩm tách biệt với spec của variant
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Specs(sp).GetProductPackagingSpecAsync(c.ProductId)));
        await app.RunAsync(sp => Specs(sp).CreateProductPackagingSpec(c.ProductId, new CreatePackagingSpecDto { Weight = 500, Width = 15, Length = 25, Height = 8 }));
        await app.RunAsync(sp => Specs(sp).UpdateProductPackagingSpecsAsync(c.ProductId, new UpdatePackagingSpecDto { Weight = 550, Width = 15, Length = 25, Height = 9, Description = "thùng" }));
        var productSpec = await app.RunAsync(sp => Specs(sp).GetProductPackagingSpecAsync(c.ProductId));
        Assert.Equal(550, productSpec.Weight);
        Assert.Equal("thùng", productSpec.Description);

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Specs(sp).UpdateProductVariantPackagingSpecsAsync(c.VariantId,
            new UpdatePackagingSpecDto { Weight = 300, Width = 10, Length = 20, Height = 0 })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Specs(sp).UpdateProductPackagingSpecsAsync(999999,
            new UpdatePackagingSpecDto { Weight = 1, Width = 1, Length = 1, Height = 1 })));
        Assert.Contains(await app.RunAsync(sp => Specs(sp).GetAllPackagingSpecsAsync()), x => x.ProductVariantId == c.VariantId);
    }
}
