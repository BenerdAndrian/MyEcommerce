using System.Collections;
using System.Net;
using System.Reflection;
using backend.Tests.Infrastructure;
using CloudinaryDotNet.Actions;
using Features.Catalog.Products.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Images;

// Live run s13 (Cloudinary thật, dev DB): upload ảnh sản phẩm luôn 415 (List<DTO có IFormFile> không [FromForm]
// → [ApiController] bind JSON); campaign/comment trả 200 dù ảnh lỗi; Cloudinary destroy lỗi vẫn bị coi là xóa xong.
public class ImageUploadTests
{

    private static bool CarriesFiles(Type type, int depth = 0)
    {
        if (typeof(IFormFile).IsAssignableFrom(type) || typeof(IFormFileCollection).IsAssignableFrom(type))
            return true;
        if (depth > 2 || type == typeof(string) || type.IsPrimitive)
            return false;
        var element = type.IsArray ? type.GetElementType()
            : type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type) ? type.GetGenericArguments()[0] : null;
        if (element != null)
            return CarriesFiles(element, depth + 1);
        return type.IsClass && type.Namespace?.StartsWith("System") != true &&
               type.GetProperties().Any(p => CarriesFiles(p.PropertyType, depth + 1));
    }

    [Fact]
    public void Every_parameter_that_carries_files_is_bound_from_the_form()
    {
        var violations = typeof(GhnWebhookController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .SelectMany(m => m.GetParameters().Select(p => (Controller: t, Action: m, Parameter: p))))
            .Where(x => CarriesFiles(x.Parameter.ParameterType))
            .Where(x =>
                x.Parameter.GetCustomAttribute<FromBodyAttribute>() != null ||
                // collection của DTO: [ApiController] không tự suy ra [FromForm]
                (x.Parameter.ParameterType != typeof(IFormFileCollection) &&
                 typeof(IEnumerable).IsAssignableFrom(x.Parameter.ParameterType) &&
                 x.Parameter.GetCustomAttribute<FromFormAttribute>() == null))
            .Select(x => $"{x.Controller.Name}.{x.Action.Name}")
            .ToList();

        Assert.Empty(violations);
    }

    private static IFormFile File(string name, string contentType = "image/png", int size = 64)
    {
        var stream = new MemoryStream(new byte[size]);
        return new FormFile(stream, 0, size, "Image", name) { Headers = new HeaderDictionary(), ContentType = contentType };
    }

    private static IProductImageService Products(IServiceProvider sp) => sp.GetRequiredService<IProductImageService>();

    private static async Task<List<ef.ProductImage>> ImagesAsync(AppHarness app, int productId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<ef.ProductImage>().AsNoTracking().Where(x => x.ProductID == productId).OrderBy(x => x.DisplayOrder).ToListAsync();
    }

    // s13: ProductImage.ProductVariantID NOT NULL + FK làm mọi lần lưu ảnh sản phẩm lỗi; nay nullable (user):
    // null = ảnh chung của sản phẩm
    [Fact]
    public async Task Product_images_keep_exactly_one_primary_and_continue_the_display_order()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var productId = (await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(
            new CreateProductDto { ProductName = "Ảnh test", Description = "d", CategoryID = 1, HasOptions = true }))).ProductID;

        // Sản phẩm chưa có ảnh: ảnh đầu tiên là ảnh chính
        await app.RunAsync(sp => Products(sp).UploadProductImagesAsync(productId,
            [new() { Image = File("a.png") }, new() { Image = File("b.png") }], "products"));
        // Lô thứ 2 không chọn ảnh chính: giữ ảnh chính cũ, thứ tự nối tiếp
        await app.RunAsync(sp => Products(sp).UploadProductImagesAsync(productId,
            [new() { Image = File("c.png") }], "products"));
        var images = await ImagesAsync(app, productId);
        Assert.Equal([0, 1, 2], images.Select(x => x.DisplayOrder).ToArray());
        Assert.Equal(images[0].Id, Assert.Single(images, x => x.IsPrimary).Id);

        // Lô thứ 3 chọn ảnh chính: ảnh mới thay ảnh chính cũ
        var result = await app.RunAsync(sp => Products(sp).UploadProductImagesAsync(productId,
            [new() { Image = File("d.png") }, new() { Image = File("e.png"), IsPrimary = true }], "products"));
        images = await ImagesAsync(app, productId);
        Assert.Equal(5, images.Count);
        Assert.Equal(4, Assert.Single(images, x => x.IsPrimary).DisplayOrder);
        Assert.Equal(2, result.Uploaded.Count);
    }

    [Fact]
    public async Task Non_image_files_are_refused_before_reaching_storage()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");

        var product = await app.RunAsync(sp => Products(sp).UploadProductImagesAsync(1,
            [new() { Image = File("doc.txt", "text/plain") }, new() { Image = File("logo.svg", "image/svg+xml") }],
            "products"));
        Assert.Equal(2, product.Failed.Count);
        Assert.Empty(product.Uploaded);
        Assert.Empty(app.Storage.Stored);   // không gọi storage cho file bị từ chối

        // Campaign 1 ảnh: thất bại thì báo lỗi (trước đây 200 và không lưu gì)
        int campaignId;
        await using (var db = app.CreateDbContext())
        {
            var campaign = new es.Campaign { Title = "C", SummaryContent = "s", Description = "d", IsActive = true, StartedAt = DateTime.UtcNow, EndedAt = DateTime.UtcNow.AddDays(1) };
            db.Set<es.Campaign>().Add(campaign);
            await db.SaveChangesAsync();
            campaignId = campaign.Id;
        }
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<es.Services.ICampaignService>()
            .AddCampaignImage(campaignId, new AddCampaignImageDto { Image = File("x.txt", "text/plain") })));
        var ok = await app.RunAsync(sp => sp.GetRequiredService<es.Services.ICampaignService>()
            .AddCampaignImage(campaignId, new AddCampaignImageDto { Image = File("banner.jpg", "image/jpeg") }));
        Assert.Single(ok.Uploaded);

        // PackagingSpec 1 ảnh: file bị từ chối → 400 kèm lý do (trước: Exception → 500), spec không được tạo
        var packaging = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IPackagingSpecService>()
            .CreateProductVariantPackagingSpec(2, new CreatePackagingSpecDto { Weight = 500m, Length = 20m, Width = 15m, Height = 10m, Image = File("spec.txt", "text/plain") })));
        Assert.StartsWith("Upload hình ảnh PackagingSpec thất bại:", packaging.Message);
    }

    [Theory]
    [InlineData("ok", true)]
    [InlineData("not found", true)]   // đã không còn trên cloud: job outbox coi như xong
    [InlineData("error", false)]
    [InlineData(null, false)]
    public void Cloudinary_deletion_result_is_checked(string? outcome, bool accepted)
    {
        var result = new DeletionResult { Result = outcome };
        if (accepted)
            CloudStorageService.EnsureDeleted(result, "p/1");
        else
            Assert.Throws<HttpRequestException>(() => CloudStorageService.EnsureDeleted(result, "p/1"));

        Assert.Throws<HttpRequestException>(() => CloudStorageService.EnsureDeleted(
            new DeletionResult { Result = "ok", Error = new Error { Message = "Invalid API key" } }, "p/1"));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, typeof(BadRequestException))]        // file hỏng: không retry
    [InlineData(HttpStatusCode.InternalServerError, typeof(HttpRequestException))] // tạm thời: Polly retry
    [InlineData((HttpStatusCode)429, typeof(HttpRequestException))]
    public void Cloudinary_upload_errors_are_classified(HttpStatusCode status, Type expected)
    {
        var result = new ImageUploadResult { StatusCode = status, Error = new Error { Message = "x" } };
        Assert.IsType(expected, Assert.ThrowsAny<Exception>(() => CloudStorageService.EnsureUploaded(result, "a.png")));
    }

    [Fact]
    public async Task Variant_specific_images_must_belong_to_the_product_and_shared_images_have_no_variant()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");

        // variant 3 thuộc sản phẩm 2 (seed) → từ chối trước khi upload
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Products(sp).UploadProductImagesAsync(1,
            [new() { Image = File("x.png"), ProductVariantId = 3 }], "products")));
        Assert.Empty(app.Storage.Stored);

        var result = await app.RunAsync(sp => Products(sp).UploadProductImagesAsync(1,
            [new() { Image = File("shared.png") }, new() { Image = File("v2.png"), ProductVariantId = 2 }], "products"));
        Assert.Equal([null, 2], result.Uploaded.Select(x => x.ProductVariantId).ToArray());

        var listed = await app.RunAsync(sp => Products(sp).GetProductImagesAsync(1));
        Assert.All(listed, x => Assert.True(x.ProductImageId > 0));
        Assert.Contains(listed, x => x.ProductVariantId == null && x.Url.EndsWith(".png"));
        Assert.Contains(listed, x => x.ProductVariantId == 2);
    }

    [Fact]
    public void A_variant_shows_its_own_images_first_then_the_products_shared_ones_never_another_variants()
    {
        var product = new ef.Product { ProductName = "p" };
        var v1 = new ProductVariants { Id = 1, Product = product };
        var v2 = new ProductVariants { Id = 2, Product = product };
        ef.ProductImage Img(string url, int? variant, bool primary = false, int order = 0) =>
            new() { ImageUrl = url, ProductVariantID = variant, IsPrimary = primary, DisplayOrder = order };

        var shared1 = Img("s1", null, primary: true, order: 0);
        var shared2 = Img("s2", null, order: 1);
        var own1 = Img("v1", 1, order: 2);
        var own2 = Img("v2", 2, order: 3);
        product.ProductImages = [shared1, shared2, own1, own2];
        v1.ProductImages = [own1];
        v2.ProductImages = [own2];
        var v3 = new ProductVariants { Id = 3, Product = product, ProductImages = [] };

        Assert.Equal(["v1", "s1", "s2"], ProductImageRules.ForVariant(v1).Select(x => x.ImageUrl).ToArray());
        Assert.Equal("v2", ProductImageRules.PrimaryUrlForVariant(v2));
        Assert.Equal(["s1", "s2"], ProductImageRules.ForVariant(v3).Select(x => x.ImageUrl).ToArray());
        Assert.Null(ProductImageRules.PrimaryUrlForVariant(null));
    }

    // s13: after-sale nhận multipart/form-data (trước đây [FromBody] JSON: không gửi được ảnh).
    // 2026-11-07: ảnh minh chứng lưu kho RIÊNG TƯ (không vào kho ảnh công khai), chữ ký file phải đúng định dạng
    [Fact]
    public async Task Return_request_photos_are_stored_with_the_request()
    {
        var (app, orderId) = await backend.Tests.Workflows.AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        int orderItemId;
        await using (var db = app.CreateDbContext())
            orderItemId = (await db.OrderItems.AsNoTracking().SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1)).Id;

        app.ActAs(3, "Customer");
        var request = await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().CreateReturnRequestAsync(new ReturnRequestModel
        {
            OrderId = orderId, OrderItemId = orderItemId, ProductVariantId = 1, Quantity = 1,
            Reason = ReturnReason.SpoiledProduct, PickUpAddressId = 1,
            ImageFiles = [Signed("damage-1.jpg", "image/jpeg", [255, 216, 255, 224]), Signed("damage-2.png", "image/png", [137, 80, 78, 71, 13, 10, 26, 10])]
        }, default));

        await using var check = app.CreateDbContext();
        var photos = await check.Set<AfterSaleImages>().AsNoTracking().Where(x => x.AfterSaleId == request.AfterSaleId).ToListAsync();
        Assert.Equal(2, photos.Count);
        Assert.All(photos, x => Assert.True(app.Documents.Stored.ContainsKey(x.PublicId!)));
        Assert.All(photos, x => Assert.False(app.Storage.Stored.ContainsKey(x.PublicId!)));

        static IFormFile Signed(string name, string contentType, byte[] header)
        {
            var bytes = header.Concat(new byte[64]).ToArray();
            return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "ImageFiles", name) { Headers = new HeaderDictionary(), ContentType = contentType };
        }
    }
}
