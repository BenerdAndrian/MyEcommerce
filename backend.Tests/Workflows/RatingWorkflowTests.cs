using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Live s13: CreateRating kiểm tra trùng bằng list đánh giá của user (luôn khác null) → không ai tạo được đánh giá.
// Quy tắc (policy 17): đánh giá cần đơn Completed chứa sản phẩm (item chưa trả hết); 1 đánh giá / user / sản phẩm.
public class RatingWorkflowTests
{
    private const int CustomerId = 3;

    [Fact]
    public async Task Buyer_rates_each_purchased_product_once_after_completion()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var ratings = (IServiceProvider sp) => sp.GetRequiredService<IRatingService>();

        List<int> productIds;
        await using (var db = app.CreateDbContext())
            productIds = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId && !x.IsGift)
                .Select(x => x.ProductVariants.ProductID).Distinct().ToListAsync();
        var first = productIds[0];

        app.ActAs(CustomerId, "Customer");
        // Đã giao nhưng chưa Completed → chưa được đánh giá
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => ratings(sp).CreateRating(first, new CreateRatingDto { Score = 5 })));

        await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(orderId));

        var created = await app.RunAsync(sp => ratings(sp).CreateRating(first, new CreateRatingDto { Score = 5 }));
        Assert.Equal(5, created.Score);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => ratings(sp).CreateRating(first, new CreateRatingDto { Score = 4 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => ratings(sp).CreateRating(first, new CreateRatingDto { Score = 6 })));

        // Một sản phẩm khác trong cùng đơn vẫn đánh giá được (trước đây bị chặn theo user)
        foreach (var other in productIds.Skip(1))
            await app.RunAsync(sp => ratings(sp).CreateRating(other, new CreateRatingDto { Score = 4 }));

        // Người chưa mua không được đánh giá
        app.ActAs(2, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => ratings(sp).CreateRating(first, new CreateRatingDto { Score = 1 })));

        // Đọc lại có tên người đánh giá (trước đây 500 khi đã có đánh giá: thiếu Include user)
        var listed = await app.RunAsync(sp => ratings(sp).GetRatingsByProductId(first));
        Assert.False(string.IsNullOrEmpty(Assert.Single(listed).Username));
        Assert.Equal(productIds.Count, (await app.RunAsync(sp => ratings(sp).GetRatingsByUserId(CustomerId))).Count());
        Assert.NotNull((await app.RunAsync(sp => ratings(sp).GetRatingById(created.RatingID))).Username);

        Assert.Equal(productIds.Count, (await app.RunAsync(sp => ratings(sp).GetAllRatings())).Count(x => x.ProductID == first || productIds.Contains(x.ProductID)));

        // s15h: chỉ người đánh giá xóa được đánh giá của mình
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => ratings(sp).DeleteRating(created.RatingID)));
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => ratings(sp).DeleteRating(created.RatingID));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => ratings(sp).DeleteRating(created.RatingID)));

        await using var check = app.CreateDbContext();
        Assert.Equal(productIds.Count - 1, await check.Set<es.Rating>().CountAsync(x => x.UserID == CustomerId));
    }
}
