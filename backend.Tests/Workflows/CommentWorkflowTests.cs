using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// C1 (user s13): chỉ khách đã mua (đơn Completed chứa sản phẩm) được bình luận; chủ comment sửa/xóa/thêm ảnh;
// admin nền tảng ẩn/hiện; comment bị ẩn không hiện công khai. Comment với tư cách shop: marketplace M1.
public class CommentWorkflowTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;

    private static ICommentService Comments(IServiceProvider sp) => sp.GetRequiredService<ICommentService>();

    private static IFormFile Png(string name)
    {
        var stream = new MemoryStream(new byte[64]);
        return new FormFile(stream, 0, 64, "Images", name) { Headers = new HeaderDictionary(), ContentType = "image/png" };
    }

    [Fact]
    public async Task Only_buyers_comment_owners_edit_and_hidden_comments_leave_public_views()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        int productId;
        await using (var db = app.CreateDbContext())
            productId = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId && !x.IsGift).Select(x => x.ProductVariants.ProductID).FirstAsync();

        // Đã giao nhưng chưa hoàn tất → chưa được bình luận
        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Comments(sp).CreateComment(productId, new CreateCommentDto { Content = "sớm quá" })));
        await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(orderId));

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Comments(sp).CreateComment(productId, new CreateCommentDto { Content = "  " })));
        var created = await app.RunAsync(sp => Comments(sp).CreateComment(productId,
            new CreateCommentDto { Content = "Hàng tốt", Images = [Png("a.png")] }));
        Assert.Single(created.Uploaded);

        var commentId = (await app.RunAsync(sp => Comments(sp).GetCommentsByProductId(productId))).Single().CommentId;
        await app.RunAsync(sp => Comments(sp).UpdateComment(commentId, new UpdateCommentDto { Content = "Hàng rất tốt" }));

        // Người chưa mua không bình luận được, không sửa được comment của người khác
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Comments(sp).CreateComment(productId, new CreateCommentDto { Content = "x" })));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Comments(sp).UpdateComment(commentId, new UpdateCommentDto { Content = "hack" })));

        // Người khác thích comment (live s13: comment đã có like thì xóa lỗi 500 do FK CommentLikes)
        await app.RunAsync(sp => Comments(sp).LikeComment(commentId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Comments(sp).LikeComment(commentId)));

                // Admin ẩn → biến mất khỏi danh sách công khai và chi tiết (trừ chủ comment/admin)
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Comments(sp).DeactivateComment(commentId));
        Assert.Empty(await app.RunAsync(sp => Comments(sp).GetCommentsByProductId(productId)));
        Assert.Equal(commentId, (await app.RunAsync(sp => Comments(sp).GetCommentById(commentId))).CommentId);
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Comments(sp).GetCommentById(commentId)));
        app.ActAs(CustomerId, "Customer");
        Assert.Equal("Hàng rất tốt", (await app.RunAsync(sp => Comments(sp).GetCommentById(commentId))).content);

        // Chủ comment xóa → ảnh vào outbox xóa cloud
        await app.RunAsync(sp => Comments(sp).DeleteComment(commentId));
        await using var check = app.CreateDbContext();
        Assert.False(await check.Set<es.Comment>().AnyAsync(x => x.Id == commentId));
        Assert.False(await check.Set<es.CommentLike>().AnyAsync(x => x.CommentId == commentId));
        Assert.Equal(created.Uploaded.Single().PublicId, (await check.ImageDeletionJobs.SingleAsync()).PublicId);
    }

    // C2 (user s13): Admin = shop, bình luận với tư cách shop (không cần đã mua), chỉ sửa comment của chính mình
    [Fact]
    public async Task The_shop_comments_as_the_shop_and_authors_only_edit_their_own()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        int productId;
        await using (var db = app.CreateDbContext())
            productId = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId && !x.IsGift).Select(x => x.ProductVariants.ProductID).FirstAsync();

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(orderId));
        await app.RunAsync(sp => Comments(sp).CreateComment(productId, new CreateCommentDto { Content = "Khách: hàng tốt" }));

        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Comments(sp).CreateComment(productId, new CreateCommentDto { Content = "Shop: cảm ơn bạn" }));
        var listed = await app.RunAsync(sp => Comments(sp).GetCommentsByProductId(productId));
        var shopComment = Assert.Single(listed, x => x.IsShopComment);
        var customerComment = Assert.Single(listed, x => !x.IsShopComment);

        await app.RunAsync(sp => Comments(sp).UpdateComment(shopComment.CommentId, new UpdateCommentDto { Content = "Shop: cảm ơn bạn nhiều" }));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Comments(sp).UpdateComment(customerComment.CommentId, new UpdateCommentDto { Content = "sửa hộ" })));

        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Comments(sp).UpdateComment(shopComment.CommentId, new UpdateCommentDto { Content = "x" })));
        Assert.True((await app.RunAsync(sp => Comments(sp).GetCommentById(shopComment.CommentId))).IsShopComment);
    }
}
