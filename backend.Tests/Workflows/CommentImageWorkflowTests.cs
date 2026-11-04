using System.Text;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15h coverage Reviews: ảnh của bình luận (thêm khi sửa / thêm riêng / xóa từng ảnh qua outbox), quyền chủ comment,
// file không phải ảnh, DB lỗi sau khi upload → xóa ảnh vừa lên cloud; danh sách Admin (kể cả ẩn) và theo người dùng
// (chỉ đang hiện); xóa rating của người khác. Cloudinary giả (FakeCloudStorage), không gọi mạng.
public class CommentImageWorkflowTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;

    private static ICommentService Comments(IServiceProvider sp) => sp.GetRequiredService<ICommentService>();

    private static IFormFile File(string name, string contentType = "image/png")
    {
        var stream = new MemoryStream(new byte[64]);
        return new FormFile(stream, 0, 64, "Images", name) { Headers = new HeaderDictionary(), ContentType = contentType };
    }

    private static async Task<(AppHarness App, int ProductId, int CommentId)> CommentAsync()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        int productId;
        await using (var db = app.CreateDbContext())
            productId = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId && !x.IsGift).Select(x => x.ProductVariants.ProductID).FirstAsync();

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(orderId));
        var created = await app.RunAsync(sp => Comments(sp).CreateComment(productId, new CreateCommentDto { Content = "Hàng tốt" }));
        return (app, productId, created.CommentId!.Value);
    }

    private static async Task<List<es.CommentImage>> ImagesAsync(AppHarness app, int commentId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<es.CommentImage>().AsNoTracking().Where(x => x.CommentId == commentId).OrderBy(x => x.Id).ToListAsync();
    }

    [Fact]
    public async Task Owner_adds_and_removes_images_and_others_cannot_touch_them()
    {
        var (app, _, commentId) = await CommentAsync();
        await using var _ = app;

        // Sửa kèm ảnh + thêm ảnh riêng; file không phải ảnh bị báo lỗi, không lưu
        await app.RunAsync(sp => Comments(sp).UpdateComment(commentId, new UpdateCommentDto { Content = "Hàng rất tốt", Images = [File("a.png")] }));
        var added = await app.RunAsync(sp => Comments(sp).AddCommentImages(commentId, new AddCommentImagesDto { Images = [File("b.png"), File("note.txt", "text/plain")] }));
        Assert.Single(added.Uploaded);
        Assert.Equal("note.txt", Assert.Single(added.Failed).FileName);
        Assert.Empty((await app.RunAsync(sp => Comments(sp).AddCommentImages(commentId, new AddCommentImagesDto { Images = [] }))).Uploaded);

        var images = await ImagesAsync(app, commentId);
        Assert.Equal(2, images.Count);

        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Comments(sp).AddCommentImages(commentId, new AddCommentImagesDto { Images = [File("x.png")] })));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Comments(sp).DeleteCommentImages(images[0].Id)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Comments(sp).AddCommentImages(999999, new AddCommentImagesDto { Images = [File("x.png")] })));

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => Comments(sp).DeleteCommentImages(images[0].Id));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Comments(sp).DeleteCommentImages(images[0].Id)));

        Assert.Equal([images[1].Id], (await ImagesAsync(app, commentId)).Select(x => x.Id));
        await using var db = app.CreateDbContext();
        Assert.Equal(images[0].PublicId, (await db.ImageDeletionJobs.AsNoTracking().SingleAsync()).PublicId);
        Assert.Equal(1, (await app.RunAsync(sp => Comments(sp).GetCommentById(commentId))).ImageCount);
    }

    // ⚙️ Upload lên cloud xong mà lưu DB lỗi → xóa ngay ảnh vừa upload (không để file mồ côi), lỗi gốc vẫn ném ra
    [Fact]
    public async Task Database_failure_after_upload_removes_the_uploaded_files()
    {
        var (app, _, commentId) = await CommentAsync();
        await using var _ = app;

        app.SaveFailure.FailNextSave = true;
        await Assert.ThrowsAsync<DbUpdateException>(() => app.RunAsync(sp =>
            Comments(sp).AddCommentImages(commentId, new AddCommentImagesDto { Images = [File("a.png"), File("b.png")] })));

        Assert.Empty(await ImagesAsync(app, commentId));
        Assert.Equal(2, app.Storage.Deleted.Count);
        Assert.Empty(app.Storage.Stored);
    }

    [Fact]
    public async Task Admin_list_includes_hidden_comments_while_the_user_list_shows_visible_ones_only()
    {
        var (app, productId, commentId) = await CommentAsync();
        await using var _ = app;

        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Comments(sp).DeactivateComment(commentId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Comments(sp).DeactivateComment(commentId)));

        var all = await app.RunAsync(sp => Comments(sp).GetAllComments());
        Assert.Contains(all, x => x.CommentId == commentId && x.ProductId == productId && !x.IsActive);
        Assert.False((await app.RunAsync(sp => Comments(sp).GetCommentById(commentId))).IsActive);
        Assert.Empty(await app.RunAsync(sp => Comments(sp).GetCommentsByUserId(CustomerId)));

        await app.RunAsync(sp => Comments(sp).ActivateComment(commentId));
        Assert.True((await app.RunAsync(sp => Comments(sp).GetCommentById(commentId))).IsActive);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Comments(sp).ActivateComment(commentId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Comments(sp).ActivateComment(999999)));
        Assert.Equal(commentId, Assert.Single(await app.RunAsync(sp => Comments(sp).GetCommentsByUserId(CustomerId))).CommentId);

        // Bỏ thích khi chưa thích, comment lạ
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Comments(sp).UnlikeComment(commentId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Comments(sp).UnlikeComment(999999)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Comments(sp).LikeComment(999999)));
    }
}
