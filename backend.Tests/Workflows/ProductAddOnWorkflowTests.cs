using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Add-on phase 1 (s15r, design/product-addons.md): Admin định nghĩa add-on theo sản phẩm / danh mục, tắt add-on danh mục cho
// một sản phẩm, sửa lựa chọn (lựa chọn bỏ đi bị tắt, không xóa), bật/tắt, xóa; khách thấy add-on chọn được + vật tư đủ tồn không.
// Sản phẩm / variant đọc từ seed của harness, không hardcode.
public class ProductAddOnWorkflowTests
{
    private static IProductAddOnService AddOns(IServiceProvider sp) => sp.GetRequiredService<IProductAddOnService>();

    private static Task<T> Run<T>(AppHarness app, Func<IProductAddOnService, Task<T>> call) => app.RunAsync(sp => call(AddOns(sp)));

    private sealed record Catalog(int ProductId, int CategoryId, int MaterialVariantId);

    // Sản phẩm đang bán + 1 variant của sản phẩm khác làm vật tư, tồn khả dụng của vật tư = `materialAvailable` (1 dòng tồn)
    private static async Task<Catalog> CatalogAsync(AppHarness app, int materialAvailable)
    {
        await using var db = app.CreateDbContext();
        var product = await db.Set<ef.Product>().AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Id).FirstAsync();
        var material = await db.Set<ProductVariants>().Where(x => x.ProductID != product.Id).OrderBy(x => x.Id).FirstAsync();

        var stocks = await db.Set<es.Stock>().Where(x => x.ProductVariantID == material.Id).OrderBy(x => x.Id).ToListAsync();
        Assert.NotEmpty(stocks);
        foreach (var stock in stocks)
            (stock.OnHand, stock.ReservedQuantity) = (0, 0);
        stocks[0].OnHand = materialAvailable + 2;
        stocks[0].ReservedQuantity = 2;
        await db.SaveChangesAsync();

        return new Catalog(product.Id, product.CategoryID, material.Id);
    }

    private static ProductAddOnUpsertDto Engraving(int productId) => new()
    {
        ProductId = productId,
        Name = "  Khắc tên  ",
        Price = 30_000m,
        InputType = AddOnInputType.Text,
        MaxTextLength = 20,
        PricingBasis = AddOnPricingBasis.PerUnit,
        IsRefundable = false,
        IsPersonalised = true
    };

    private static ProductAddOnUpsertDto GiftWrap(int categoryId, int materialVariantId) => new()
    {
        CategoryId = categoryId,
        Name = "Gói quà",
        InputType = AddOnInputType.Choice,
        PricingBasis = AddOnPricingBasis.PerLine,
        MaterialVariantId = materialVariantId,
        MaterialQuantity = 2,
        Choices = [new() { Label = "Giấy đỏ", Price = 15_000m }, new() { Label = "Giấy xanh", Price = 0m }]
    };

    [Fact]
    public async Task Admin_defines_addons_and_customer_sees_the_selectable_ones()
    {
        await using var app = new AppHarness();
        var catalog = await CatalogAsync(app, materialAvailable: 3);
        await app.ActAsAdminOperatorAsync(1);

        var engraving = await Run(app, s => s.CreateAsync(Engraving(catalog.ProductId)));
        Assert.Equal("Khắc tên", engraving.Name);
        Assert.Equal(20, engraving.MaxTextLength);
        var wrap = await Run(app, s => s.CreateAsync(GiftWrap(catalog.CategoryId, catalog.MaterialVariantId)));
        Assert.Equal(0m, wrap.Price);
        Assert.NotNull(wrap.MaterialSku);
        Assert.Equal(["Giấy đỏ", "Giấy xanh"], wrap.Choices.Select(x => x.Label));

        // Khách (ẩn danh cũng được): add-on riêng của sản phẩm trước, rồi add-on danh mục; vật tư 2 / dòng, còn 3 → đủ
        app.ActAs(3, "Customer");
        var options = await Run(app, s => s.GetForProductAsync(catalog.ProductId, 1));
        Assert.Equal([engraving.AddOnId, wrap.AddOnId], options.Select(x => x.AddOnId));
        Assert.All(options, x => Assert.True(x.Available));
        Assert.True(options[0].IsPersonalised);
        Assert.Equal(2, options[1].Choices.Count);

        // Tính theo dòng: số lượng không đổi nhu cầu vật tư; hết vật tư → không chọn được
        Assert.True((await Run(app, s => s.GetForProductAsync(catalog.ProductId, 5)))[1].Available);
        await using (var db = app.CreateDbContext())
        {
            var stock = await db.Set<es.Stock>().Where(x => x.ProductVariantID == catalog.MaterialVariantId && x.OnHand > 0).SingleAsync();
            stock.ReservedQuantity = stock.OnHand - 1;
            await db.SaveChangesAsync();
        }
        Assert.False((await Run(app, s => s.GetForProductAsync(catalog.ProductId, 1)))[1].Available);
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, s => s.GetForProductAsync(catalog.ProductId, 0)));

        // Admin tắt add-on danh mục cho riêng sản phẩm này; add-on riêng của sản phẩm không "tắt theo danh mục" được
        await app.ActAsAdminOperatorAsync(1);
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, s => s.SetExclusionsAsync(catalog.ProductId, [engraving.AddOnId])));
        var excluded = await Run(app, s => s.SetExclusionsAsync(catalog.ProductId, [wrap.AddOnId, wrap.AddOnId]));
        Assert.Equal([wrap.AddOnId], excluded.Select(x => x.AddOnId));
        Assert.Equal([engraving.AddOnId], (await Run(app, s => s.GetForProductAsync(catalog.ProductId, 1))).Select(x => x.AddOnId));
        Assert.Empty(await Run(app, s => s.SetExclusionsAsync(catalog.ProductId, [])));

        // Tắt add-on → khách không thấy; Admin vẫn thấy khi includeInactive
        await Run(app, s => s.SetActiveAsync(engraving.AddOnId, false));
        Assert.Equal([wrap.AddOnId], (await Run(app, s => s.GetForProductAsync(catalog.ProductId, 1))).Select(x => x.AddOnId));
        Assert.Single(await Run(app, s => s.GetAllAsync(catalog.ProductId, null, includeInactive: true)));
        Assert.Empty(await Run(app, s => s.GetAllAsync(catalog.ProductId, null, includeInactive: false)));

        // Sản phẩm ngừng bán: 404
        await using (var db = app.CreateDbContext())
        {
            var product = await db.Set<ef.Product>().SingleAsync(x => x.Id == catalog.ProductId);
            product.IsActive = false;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<NotFoundException>(() => Run(app, s => s.GetForProductAsync(catalog.ProductId, 1)));
    }

    [Fact]
    public async Task Updating_choices_edits_adds_and_deactivates_but_never_deletes()
    {
        await using var app = new AppHarness();
        var catalog = await CatalogAsync(app, materialAvailable: 10);
        await app.ActAsAdminOperatorAsync(1);
        var wrap = await Run(app, s => s.CreateAsync(GiftWrap(catalog.CategoryId, catalog.MaterialVariantId)));
        var (red, blue) = (wrap.Choices[0], wrap.Choices[1]);

        var update = GiftWrap(catalog.CategoryId, catalog.MaterialVariantId);
        update.Choices = [new() { ChoiceId = red.ChoiceId, Label = "Giấy đỏ nhung", Price = 20_000m }, new() { Label = "Giấy vàng", Price = 5_000m }];
        var updated = await Run(app, s => s.UpdateAsync(wrap.AddOnId, update));

        Assert.Equal(3, updated.Choices.Count);
        Assert.Equal(("Giấy đỏ nhung", 20_000m, true), updated.Choices.Where(x => x.ChoiceId == red.ChoiceId).Select(x => (x.Label, x.Price, x.IsActive)).Single());
        Assert.False(updated.Choices.Single(x => x.ChoiceId == blue.ChoiceId).IsActive);
        Assert.True(updated.Choices.Single(x => x.Label == "Giấy vàng").IsActive);

        app.ActAs(3, "Customer");
        var option = (await Run(app, s => s.GetForProductAsync(catalog.ProductId, 1))).Single(x => x.AddOnId == wrap.AddOnId);
        Assert.Equal(["Giấy đỏ nhung", "Giấy vàng"], option.Choices.Select(x => x.Label));

        // Lựa chọn của add-on khác / gửi trùng → 400; tắt hết lựa chọn → 400
        await app.ActAsAdminOperatorAsync(1);
        update.Choices = [new() { ChoiceId = 999_999, Label = "X", Price = 0 }];
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, s => s.UpdateAsync(wrap.AddOnId, update)));
        update.Choices = [new() { ChoiceId = red.ChoiceId, Label = "A", Price = 0 }, new() { ChoiceId = red.ChoiceId, Label = "B", Price = 0 }];
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, s => s.UpdateAsync(wrap.AddOnId, update)));
        update.Choices = [new() { ChoiceId = red.ChoiceId, Label = "A", Price = 0, IsActive = false }];
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, s => s.UpdateAsync(wrap.AddOnId, update)));
    }

    [Fact]
    public async Task Invalid_definitions_and_unknown_references_are_refused_and_delete_cascades()
    {
        await using var app = new AppHarness();
        var catalog = await CatalogAsync(app, materialAvailable: 1);
        await app.ActAsAdminOperatorAsync(1);

        var both = Engraving(catalog.ProductId);
        both.CategoryId = catalog.CategoryId;
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, s => s.CreateAsync(both)));
        var negative = Engraving(catalog.ProductId);
        negative.Price = -1;
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, s => s.CreateAsync(negative)));
        var noLength = Engraving(catalog.ProductId);
        noLength.MaxTextLength = null;
        await Assert.ThrowsAsync<BadRequestException>(() => Run(app, s => s.CreateAsync(noLength)));
        var unknownProduct = Engraving(999_999);
        await Assert.ThrowsAsync<NotFoundException>(() => Run(app, s => s.CreateAsync(unknownProduct)));
        await Assert.ThrowsAsync<NotFoundException>(() => Run(app, s => s.CreateAsync(GiftWrap(catalog.CategoryId, 999_999))));
        await Assert.ThrowsAsync<NotFoundException>(() => Run(app, s => s.GetAsync(999_999)));

        // Giá 0 được phép (user 2026-10-23)
        var free = Engraving(catalog.ProductId);
        free.Price = 0;
        var created = await Run(app, s => s.CreateAsync(free));
        Assert.Equal(0m, created.Price);

        var wrap = await Run(app, s => s.CreateAsync(GiftWrap(catalog.CategoryId, catalog.MaterialVariantId)));
        await Run(app, s => s.SetExclusionsAsync(catalog.ProductId, [wrap.AddOnId]));
        await app.RunAsync(sp => AddOns(sp).DeleteAsync(wrap.AddOnId));

        await using var db = app.CreateDbContext();
        Assert.False(await db.Set<ProductAddOn>().AnyAsync(x => x.Id == wrap.AddOnId));
        Assert.False(await db.Set<ProductAddOnChoice>().AnyAsync(x => x.AddOnId == wrap.AddOnId));
        Assert.False(await db.Set<ProductAddOnExclusion>().AnyAsync(x => x.AddOnId == wrap.AddOnId));
    }

    [Fact]
    public void Rules_charge_material_and_selection()
    {
        Assert.Equal(3, ProductAddOnRules.ChargeQuantity(AddOnPricingBasis.PerUnit, 3));
        Assert.Equal(1, ProductAddOnRules.ChargeQuantity(AddOnPricingBasis.PerLine, 3));
        Assert.Equal(0, ProductAddOnRules.MaterialNeeded(null, 2, AddOnPricingBasis.PerUnit, 3));
        Assert.Equal(6, ProductAddOnRules.MaterialNeeded(7, 2, AddOnPricingBasis.PerUnit, 3));
        Assert.Equal(2, ProductAddOnRules.MaterialNeeded(7, 2, AddOnPricingBasis.PerLine, 3));

        Assert.Null(ProductAddOnRules.ValidateSelection(AddOnInputType.Text, 5, null, null, "Minh"));
        Assert.NotNull(ProductAddOnRules.ValidateSelection(AddOnInputType.Text, 5, null, null, "  "));
        Assert.NotNull(ProductAddOnRules.ValidateSelection(AddOnInputType.Text, 3, null, null, "Minh"));
        Assert.Null(ProductAddOnRules.ValidateSelection(AddOnInputType.Choice, null, 1, true, null));
        Assert.NotNull(ProductAddOnRules.ValidateSelection(AddOnInputType.Choice, null, 1, false, null));
        Assert.NotNull(ProductAddOnRules.ValidateSelection(AddOnInputType.Choice, null, null, null, null));
        Assert.Null(ProductAddOnRules.ValidateSelection(AddOnInputType.None, null, null, null, null));
        Assert.NotNull(ProductAddOnRules.ValidateSelection(AddOnInputType.None, null, null, null, "x"));

        var duplicate = new ProductAddOnRules.Definition("Gói", null, 0, AddOnInputType.Choice, null, AddOnPricingBasis.PerLine,
            null, 1, null, 1, [("Đỏ", 0m, true), (" đỏ ", 0m, true)]);
        Assert.NotNull(ProductAddOnRules.ValidateDefinition(duplicate));
        var choicesOnText = new ProductAddOnRules.Definition("Khắc", null, 0, AddOnInputType.Text, 10, AddOnPricingBasis.PerUnit,
            1, null, null, 1, [("A", 0m, true)]);
        Assert.NotNull(ProductAddOnRules.ValidateDefinition(choicesOnText));
        var badMaterial = new ProductAddOnRules.Definition("Gói", null, 0, AddOnInputType.None, null, AddOnPricingBasis.PerLine,
            1, null, 5, 0, []);
        Assert.NotNull(ProductAddOnRules.ValidateDefinition(badMaterial));
    }
}
