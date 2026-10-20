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

    // Trả lời 1 cấp (user s14, làm s15): shop hoặc khách đã mua trả lời bình luận gốc; không trả lời câu trả lời;
    // tác giả gốc được báo; danh sách công khai lồng trả lời dưới bình luận gốc; xóa gốc xóa luôn trả lời.
    [Fact]
    public async Task Replies_are_one_level_notify_the_root_author_and_are_removed_with_their_root()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        int productId;
        await using (var db = app.CreateDbContext())
            productId = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId && !x.IsGift).Select(x => x.ProductVariants.ProductID).FirstAsync();

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(orderId));
        var rootId = (await app.RunAsync(sp => Comments(sp).CreateComment(productId, new CreateCommentDto { Content = "Pin dùng được bao lâu?" }))).CommentId!.Value;

        // Shop trả lời (không cần đã mua) kèm ảnh
        app.ActAs(1, "Admin");
        var shopReply = await app.RunAsync(sp => Comments(sp).ReplyToComment(rootId, new CreateCommentDto { Content = "Khoảng 2 ngày ạ", Images = [Png("r.png")] }));
        Assert.NotNull(shopReply.CommentId);
        Assert.Single(shopReply.Uploaded);

        // Không trả lời một câu trả lời; người chưa mua không trả lời được
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Comments(sp).ReplyToComment(shopReply.CommentId!.Value, new CreateCommentDto { Content = "lồng" })));
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Comments(sp).ReplyToComment(rootId, new CreateCommentDto { Content = "chưa mua" })));

        // Tác giả tự trả lời chính mình: không tự báo cho mình
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => Comments(sp).ReplyToComment(rootId, new CreateCommentDto { Content = "Cảm ơn shop" }));

        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using (var db = app.CreateDbContext())
        {
            var notices = await db.UserNotifications.AsNoTracking().Include(x => x.Notification)
                .Where(x => x.UserId == CustomerId && x.Notification.NotificationType == NotificationTypes.CommentReplied).ToListAsync();
            Assert.Equal("Shop đã trả lời bình luận của bạn", Assert.Single(notices).Notification.NotificationTitle);
        }

        // Công khai: chỉ bình luận gốc, 2 trả lời lồng bên trong theo thứ tự thời gian
        var list = await app.RunAsync(sp => Comments(sp).GetCommentsByProductId(productId));
        var root = Assert.Single(list);
        Assert.Equal(rootId, root.CommentId);
        Assert.Equal(2, root.ReplyCount);
        Assert.True(root.Replies[0].IsShopComment);
        Assert.Equal(1, root.Replies[0].ImageCount);
        Assert.All(root.Replies, x => Assert.Equal(rootId, x.ParentCommentId));
        Assert.Equal(2, (await app.RunAsync(sp => Comments(sp).GetCommentById(rootId))).Replies.Count);

        // Ẩn một trả lời → biến khỏi luồng công khai
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Comments(sp).DeactivateComment(shopReply.CommentId!.Value));
        Assert.Equal(1, Assert.Single(await app.RunAsync(sp => Comments(sp).GetCommentsByProductId(productId))).ReplyCount);

        // Xóa bình luận gốc: trả lời + ảnh của trả lời (outbox) đi cùng
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => Comments(sp).DeleteComment(rootId));
        await using (var db = app.CreateDbContext())
        {
            Assert.False(await db.Comments.AnyAsync(x => x.ProductId == productId));
            Assert.Contains(shopReply.Uploaded[0].PublicId, await db.Set<ImageDeletionJob>().AsNoTracking().Select(x => x.PublicId).ToListAsync());
        }
    }

    [Fact]
    public async Task A_comment_is_liked_once_per_user_and_the_counter_follows_like_and_unlike()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        int productId;
        await using (var db = app.CreateDbContext())
            productId = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId && !x.IsGift).Select(x => x.ProductVariants.ProductID).FirstAsync();
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(orderId));
        var id = (await app.RunAsync(sp => Comments(sp).CreateComment(productId, new CreateCommentDto { Content = "ok" }))).CommentId!.Value;

        app.ActAs(OtherCustomerId, "Customer");
        await app.RunAsync(sp => Comments(sp).LikeComment(id));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Comments(sp).LikeComment(id)));
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Comments(sp).LikeComment(id));
        Assert.Equal(2, (await app.RunAsync(sp => Comments(sp).GetCommentById(id))).LikeCount);

        // DB chặn bản ghi like trùng kể cả khi bỏ qua kiểm tra ở service (2 request cùng lúc)
        await using (var db = app.CreateDbContext())
        {
            db.Set<es.CommentLike>().Add(new es.CommentLike { CommentId = id, UserId = OtherCustomerId });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        app.ActAs(OtherCustomerId, "Customer");
        await app.RunAsync(sp => Comments(sp).UnlikeComment(id));
        Assert.Equal(1, (await app.RunAsync(sp => Comments(sp).GetCommentById(id))).LikeCount);
    }
}
