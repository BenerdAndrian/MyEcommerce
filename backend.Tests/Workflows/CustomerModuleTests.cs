using backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Lỗi tìm thấy bằng live E2E trên dev DB (s12): wishlist, chi tiết tag, geocoding mặc định, danh sách rỗng.
public class CustomerModuleTests
{
    private const int CustomerId = 3;

    [Fact]
    public async Task Wishlist_works_for_products_without_images_or_variants()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var bare = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto { ProductName = "Không ảnh không variant", Description = "d", CategoryID = 1 }));

        app.ActAs(CustomerId, "Customer");
        var wishlist = (IServiceProvider sp) => sp.GetRequiredService<IWishlistService>();
        var added = await app.RunAsync(sp => wishlist(sp).AddProductToWishlist(new AddWishlistItemDto { ProductId = bare.ProductID }));
        await app.RunAsync(sp => wishlist(sp).AddProductToWishlist(new AddWishlistItemDto { ProductId = 1 }));

        Assert.Null(added.PrimaryImage);
        var mine = await app.RunAsync(sp => wishlist(sp).GetMyWishlist());
        Assert.Equal(2, mine.Count);
        Assert.Equal(0m, mine.Single(x => x.ProductId == bare.ProductID).MinPrice);
        Assert.True(mine.Single(x => x.ProductId == 1).MinPrice > 0);
    }

    [Fact]
    public async Task Tag_detail_lists_tagged_products_with_prices()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var tags = (IServiceProvider sp) => sp.GetRequiredService<ITagService>();
        await app.RunAsync(sp => tags(sp).CreateTag(new CreateTagDto { TagCode = "hot", Title = "Bán chạy", Description = "d", Slug = "hot" }));
        var tagId = (await app.RunAsync(sp => tags(sp).GetAllTags())).Single().TagId;
        await app.RunAsync(sp => tags(sp).AddTagToProduct(1, tagId));

        var detail = await app.RunAsync(sp => tags(sp).GetTagById(tagId));

        var product = Assert.Single(detail.Products);
        Assert.True(product.ProductMinPrice > 0);
    }

    [Fact]
    public void Geocoding_defaults_to_the_only_provider()
    {
        Assert.Equal(GeocodingProviderCodes.Mapbox, new GeocodingOptions().DefaultProvider);
    }

    [Fact]
    public async Task Empty_collections_are_not_errors()
    {
        await using var app = new AppHarness();

        // Admin xem địa chỉ của user chưa có địa chỉ: rỗng (seller01 không có địa chỉ trong seed)
        app.ActAs(1, "Admin");
        Assert.Empty(await app.RunAsync(sp => sp.GetRequiredService<IUserAddressService>().GetUserAddressesByUserIdAsync(2)));

        // Xóa hết giỏ khi chưa có giỏ: no-op
        app.ActAs(2, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().DeleteAllCartItemsCore());
    }
}
