using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Thông số kỹ thuật (s15e "hoàn thiện attribute"): một luật giá trị theo kiểu cho sản phẩm + variant, sửa giá trị,
// displayValue, thông số trong chi tiết sản phẩm/variant, danh sách attribute đủ đơn vị/kiểu, đổi kiểu bị chặn khi
// sản phẩm HOẶC variant đang dùng, xóa đang dùng → 409.
public class AttributeWorkflowTests
{
    private static AppHarness NewApp()
    {
        var app = new AppHarness();
        app.ActAs(1, "Admin");
        return app;
    }

    private static Task<T> Run<TService, T>(AppHarness app, Func<TService, Task<T>> call) where TService : notnull =>
        app.RunAsync(sp => call(sp.GetRequiredService<TService>()));

    private static Task Run<TService>(AppHarness app, Func<TService, Task> call) where TService : notnull =>
        app.RunAsync(sp => call(sp.GetRequiredService<TService>()));

    private static Task<AttributeResponseDto> AttributeAsync(AppHarness app, string name, AttributeDataType type, string? unit = null) =>
        Run<IAttributeService, AttributeResponseDto>(app, s => s.CreateAttributeAsync(new CreateAttributeDto { Name = name, Unit = unit, DataType = type }));

    [Theory]
    [InlineData(AttributeDataType.Decimal, "inch", null, "6.10", null, null, "6.1 inch")]
    [InlineData(AttributeDataType.Integer, "mAh", null, null, null, 4000, "4000 mAh")]
    [InlineData(AttributeDataType.Boolean, "x", null, null, true, null, "Có")]
    [InlineData(AttributeDataType.Boolean, null, null, null, false, null, "Không")]
    [InlineData(AttributeDataType.String, null, "Nhôm", null, null, null, "Nhôm")]
    public void Display_value_formats_by_type_with_unit(AttributeDataType type, string? unit, string? s, string? d, bool? b, int? i, string expected)
    {
        var dec = d == null ? (decimal?)null : decimal.Parse(d, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expected, AttributeValueRules.Display(type, unit, s, dec, b, i));
    }

    [Fact]
    public void Normalize_keeps_only_the_value_of_the_type_and_requires_it()
    {
        var v = AttributeValueRules.Normalize(AttributeDataType.Integer, "thừa", 1.5m, true, 3);
        Assert.Equal(new AttributeValueRules.AttributeValue(null, null, null, 3), v);
        Assert.Equal(" x ".Trim(), AttributeValueRules.Normalize(AttributeDataType.String, " x ", null, null, null).ValueString);
        Assert.Throws<BadRequestException>(() => AttributeValueRules.Normalize(AttributeDataType.Decimal, "6.1", null, null, null));
        Assert.Throws<BadRequestException>(() => AttributeValueRules.Normalize(AttributeDataType.String, "   ", null, null, null));
        Assert.Throws<BadRequestException>(() => AttributeValueRules.Normalize(AttributeDataType.Boolean, null, null, null, null));
    }

    [Fact]
    public async Task Product_attributes_are_typed_editable_and_shown_in_product_detail()
    {
        await using var app = NewApp();
        var screen = await AttributeAsync(app, "Màn hình", AttributeDataType.Decimal, "inch");
        var waterproof = await AttributeAsync(app, "Chống nước", AttributeDataType.Boolean);

        // Danh sách đủ đơn vị + kiểu
        var all = await Run<IAttributeService, List<AttributeResponseDto>>(app, s => s.GetAllAttributesAsync());
        var listed = Assert.Single(all, x => x.AttributeId == screen.AttributeId);
        Assert.Equal(("inch", AttributeDataType.Decimal), (listed.Unit, listed.DataType));

        var created = await Run<IProductAttributeService, ProductAttributeResponseDto>(app, s => s.CreateAsync(1,
            new CreateProductAttributeDto { AttributeId = screen.AttributeId, ValueDecimal = 6.1m, ValueString = "thừa" }));
        Assert.Null(created.ValueString);
        Assert.Equal("6.1 inch", created.DisplayValue);
        await Run<IProductAttributeService, ProductAttributeResponseDto>(app, s => s.CreateAsync(1,
            new CreateProductAttributeDto { AttributeId = waterproof.AttributeId, ValueBool = true }));

        // Sửa giá trị: lưu thật, sai kiểu → 400, id thuộc sản phẩm khác → 404
        var updated = await Run<IProductAttributeService, ProductAttributeResponseDto>(app, s => s.UpdateAsync(1, created.ProductAttributeId,
            new UpdateAttributeValueDto { ValueDecimal = 6.7m }));
        Assert.Equal("6.7 inch", updated.DisplayValue);
        await using (var db = app.CreateDbContext())
        {
            var row = await db.Set<ProductAttribute>().AsNoTracking().SingleAsync(x => x.Id == created.ProductAttributeId);
            Assert.Equal(6.7m, row.ValueDecimal);
            Assert.NotNull(row.UpdatedAt);
        }
        await Assert.ThrowsAsync<BadRequestException>(() => Run<IProductAttributeService, ProductAttributeResponseDto>(app, s => s.UpdateAsync(1, created.ProductAttributeId,
            new UpdateAttributeValueDto { ValueString = "to" })));
        await Assert.ThrowsAsync<NotFoundException>(() => Run<IProductAttributeService, ProductAttributeResponseDto>(app, s => s.UpdateAsync(2, created.ProductAttributeId,
            new UpdateAttributeValueDto { ValueDecimal = 1 })));

        // Chi tiết sản phẩm kèm thông số (khách xem được)
        app.ActAs(3, "Customer");
        var detail = await Run<IProductService, ProductResponseDto>(app, s => s.GetProductById(1));
        Assert.Contains(detail.Attributes!, x => x.AttributeName == "Màn hình" && x.DisplayValue == "6.7 inch");
        Assert.Contains(detail.Attributes!, x => x.AttributeName == "Chống nước" && x.DisplayValue == "Có");
        var list = await Run<IProductService, PagedResult<ProductResponseDto>>(app, s => s.GetProductsAsync(new ProductQueryDto()));
        Assert.All(list.Items, x => Assert.Null(x.Attributes));   // danh sách không nạp thông số
        app.ActAs(1, "Admin");

        // Đang dùng: không xóa attribute, không đổi kiểu; xóa giá trị rồi mới xóa được
        await Assert.ThrowsAsync<ConflictException>(() => Run<IAttributeService>(app, s => s.DeleteAttributeAsync(waterproof.AttributeId)));
        var waterproofValue = detail.Attributes!.Single(x => x.AttributeId == waterproof.AttributeId);
        await Run<IProductAttributeService>(app, s => s.DeleteAsync(1, waterproofValue.ProductAttributeId));
        await Run<IAttributeService>(app, s => s.DeleteAttributeAsync(waterproof.AttributeId));
        await Assert.ThrowsAsync<NotFoundException>(() => Run<IAttributeService, AttributeResponseDto>(app, s => s.GetAttributeByIdAsync(waterproof.AttributeId)));
    }

    [Fact]
    public async Task Variant_specifications_are_editable_shown_in_variant_detail_and_lock_the_attribute_type()
    {
        await using var app = NewApp();
        var weight = await AttributeAsync(app, "Khối lượng máy", AttributeDataType.Integer, "g");

        var spec = await Run<IProductVariantSpecificationService, ProductVariantSpecificationResponseDto>(app, s => s.CreateAsync(1,
            new CreateProductVariantSpecificationDto { SpecificationId = weight.AttributeId, ValueInt = 171 }));
        var updated = await Run<IProductVariantSpecificationService, ProductVariantSpecificationResponseDto>(app, s => s.UpdateAsync(spec.ProductVariantAttributeId,
            new UpdateAttributeValueDto { ValueInt = 187, ValueDecimal = 9 }));
        Assert.Equal((187, (decimal?)null, "187 g"), (updated.ValueInt!.Value, updated.ValueDecimal, updated.DisplayValue));
        await Assert.ThrowsAsync<BadRequestException>(() => Run<IProductVariantSpecificationService, ProductVariantSpecificationResponseDto>(app, s => s.UpdateAsync(spec.ProductVariantAttributeId,
            new UpdateAttributeValueDto { ValueString = "nặng" })));
        await Assert.ThrowsAsync<NotFoundException>(() => Run<IProductVariantSpecificationService, ProductVariantSpecificationResponseDto>(app, s => s.UpdateAsync(999999,
            new UpdateAttributeValueDto { ValueInt = 1 })));

        var detail = await Run<IProductVariantService, GetProductVariantOptionValueResponseDto>(app, s => s.GetProductVariantDetailByProductId(1));
        Assert.Contains(detail.Specifications, x => x.AttributeId == weight.AttributeId && x.DisplayValue == "187 g");

        // Chỉ variant dùng attribute: vẫn không đổi kiểu được (trước chỉ xét thuộc tính sản phẩm)
        await Assert.ThrowsAsync<ConflictException>(() => Run<IAttributeService, AttributeResponseDto>(app, s => s.UpdateAttributeAsync(weight.AttributeId,
            new UpdateAttributeDto { Name = "Khối lượng máy", Unit = "g", DataType = AttributeDataType.String })));
        // Đổi tên/đơn vị (giữ kiểu) được
        var renamed = await Run<IAttributeService, AttributeResponseDto>(app, s => s.UpdateAttributeAsync(weight.AttributeId,
            new UpdateAttributeDto { Name = "Trọng lượng", Unit = "gram", DataType = AttributeDataType.Integer }));
        Assert.Equal("gram", renamed.Unit);
        Assert.Equal("187 gram", (await Run<IProductVariantSpecificationService, ProductVariantSpecificationResponseDto>(app, s => s.GetByIdAsync(spec.ProductVariantAttributeId))).DisplayValue);
    }
}
