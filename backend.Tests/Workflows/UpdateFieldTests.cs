using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s14 audit: PUT/PATCH nhận trường nhưng không lưu (hoặc ghi đè trường khác).
public class UpdateFieldTests
{
    private const int AdminId = 1;
    private const int CustomerId = 3;

    [Fact]
    public async Task Category_update_changes_name_and_description_and_keeps_created_at()
    {
        await using var app = new AppHarness();
        DateTime createdAt;
        await using (var db = app.CreateDbContext())
            createdAt = (await db.Set<es.Category>().AsNoTracking().SingleAsync(x => x.Id == 1)).CreatedAt;

        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<ICategoryService>().UpdateCategory(1,
            new UpdateCategoryDto { CategoryName = "  Điện thoại mới ", CategoryDescription = "Mô tả" }));

        await using (var db = app.CreateDbContext())
        {
            var category = await db.Set<es.Category>().AsNoTracking().SingleAsync(x => x.Id == 1);
            Assert.Equal(("Điện thoại mới", "Mô tả", createdAt), (category.CategoryName, category.CategoryDescription, category.CreatedAt));
            Assert.NotNull(category.UpdatedAt);
        }
    }

    [Fact]
    public async Task Attribute_update_saves_unit_and_type_but_refuses_a_type_change_once_products_use_it()
    {
        await using var app = new AppHarness();
        int freeId, usedId;
        await using (var db = app.CreateDbContext())
        {
            var free = new Attribute { Name = "Dung lượng pin", DataType = AttributeDataType.String };
            var used = new Attribute { Name = "Trọng lượng", DataType = AttributeDataType.Decimal, Unit = "g" };
            db.AddRange(free, used);
            await db.SaveChangesAsync();
            db.Add(new ProductAttribute { ProductId = 1, AttributeId = used.Id, ValueDecimal = 180m });
            await db.SaveChangesAsync();
            (freeId, usedId) = (free.Id, used.Id);
        }

        app.ActAs(AdminId, "Admin");
        IAttributeService Attributes(IServiceProvider sp) => sp.GetRequiredService<IAttributeService>();

        var updated = await app.RunAsync(sp => Attributes(sp).UpdateAttributeAsync(freeId,
            new UpdateAttributeDto { Name = "Dung lượng pin", Unit = " mAh ", DataType = AttributeDataType.Integer }));
        Assert.Equal(("mAh", AttributeDataType.Integer), (updated.Unit, updated.DataType));

        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Attributes(sp).UpdateAttributeAsync(usedId,
            new UpdateAttributeDto { Name = "Trọng lượng", Unit = "g", DataType = AttributeDataType.String })));
        // Cùng kiểu: đổi đơn vị vẫn được
        await app.RunAsync(sp => Attributes(sp).UpdateAttributeAsync(usedId,
            new UpdateAttributeDto { Name = "Trọng lượng", Unit = "kg", DataType = AttributeDataType.Decimal }));

        await using (var db = app.CreateDbContext())
        {
            var free = await db.Set<Attribute>().AsNoTracking().SingleAsync(x => x.Id == freeId);
            var used = await db.Set<Attribute>().AsNoTracking().SingleAsync(x => x.Id == usedId);
            Assert.Equal(("mAh", AttributeDataType.Integer), (free.Unit, free.DataType));
            Assert.Equal(("kg", AttributeDataType.Decimal), (used.Unit, used.DataType));
        }
    }

    [Fact]
    public async Task Warehouse_update_without_address_change_persists_name_active_flag_and_contact_phone()
    {
        await using var app = new AppHarness();
        Warehouse before;
        await using (var db = app.CreateDbContext())
        {
            // Test setup: kho VN cần phường/tỉnh (seed harness không có danh mục địa giới)
            var warehouse = await db.Set<Warehouse>().SingleAsync(x => x.Id == 2);
            var province = new es.Province { CountryId = warehouse.CountryId, FullName = "Thành phố Hà Nội" };
            db.Add(province);
            await db.SaveChangesAsync();
            var ward = new es.Ward { ProvinceId = province.Id, FullName = "Phường Cầu Giấy" };
            db.Add(ward);
            await db.SaveChangesAsync();
            (warehouse.ProvinceId, warehouse.WardId, warehouse.StateProvince, warehouse.City) = (province.Id, ward.Id, null, null);
            // Kho đã có tọa độ (kho chưa có tọa độ bắt buộc geocode lại khi sửa, xem UserAddressWorkflowTests)
            (warehouse.Latitude, warehouse.Longitude) = (21.0368, 105.7826);
            await db.SaveChangesAsync();
            before = await db.Set<Warehouse>().AsNoTracking().SingleAsync(x => x.Id == 2);
        }

        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IWarehouseService>().UpdateAsync(2, new UpdateWarehouseDto
        {
            WarehouseName = "Kho Hà Nội (mới)",
            AddressDetail = before.AddressDetail,
            StateProvince = before.StateProvince,
            City = before.City,
            PostalCode = before.PostalCode,
            ProvinceId = before.ProvinceId,
            WardId = before.WardId,
            CountryId = before.CountryId,
            ContactPhone = " 0901234567 ",
            IsActive = false
        }));

        await using (var db = app.CreateDbContext())
        {
            var after = await db.Set<Warehouse>().AsNoTracking().SingleAsync(x => x.Id == 2);
            Assert.Equal(("Kho Hà Nội (mới)", false, "0901234567"), (after.WarehouseName, after.IsActive, after.ContactPhone));
            Assert.Equal((before.Latitude, before.Longitude), (after.Latitude, after.Longitude));
        }
    }

    [Fact]
    public async Task Packaging_spec_update_rejects_non_positive_dimensions_like_create()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IPackagingSpecService>()
            .UpdateProductVariantPackagingSpecsAsync(1, new UpdatePackagingSpecDto { Weight = 0m, Length = 20m, Width = 15m, Height = 10m })));

        await using (var db = app.CreateDbContext())
            Assert.Equal(500m, (await db.Set<PackagingSpec>().AsNoTracking().SingleAsync(x => x.ProductVariantId == 1 && x.Quantity == 1)).Weight);
    }

    [Fact]
    public async Task Images_sent_with_a_comment_update_are_added_instead_of_dropped()
    {
        await using var app = new AppHarness();
        int commentId;
        await using (var db = app.CreateDbContext())
        {
            var comment = new es.Comment { ProductId = 1, UserId = CustomerId, Content = "Tốt", CreatedAt = DateTime.UtcNow };
            db.Add(comment);
            await db.SaveChangesAsync();
            commentId = comment.Id;
        }

        app.ActAs(CustomerId, "Customer");
        var image = new FormFile(new MemoryStream(new byte[64]), 0, 64, "Images", "b.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
        await app.RunAsync(sp => sp.GetRequiredService<ICommentService>().UpdateComment(commentId,
            new UpdateCommentDto { Content = "Rất tốt", Images = [image] }));

        await using (var db = app.CreateDbContext())
        {
            var comment = await db.Set<es.Comment>().AsNoTracking().Include(x => x.CommentImages).SingleAsync(x => x.Id == commentId);
            Assert.Equal("Rất tốt", comment.Content);
            Assert.Single(comment.CommentImages);
        }
    }
}
