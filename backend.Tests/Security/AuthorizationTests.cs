using System.Reflection;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Security;

// Audit phân quyền (s11): endpoint ghi phải yêu cầu đăng nhập; tài nguyên của khách chỉ chủ sở hữu thao tác.
public class AuthorizationTests
{
    private const int OwnerId = 3;
    private const int OtherCustomerId = 2;
    private const int AdminId = 1;

    // Endpoint ghi được phép ẩn danh (có lý do): đăng nhập/đăng ký, webhook (xác thực bằng chữ ký/secret header),
    // đọc danh sách quốc gia qua POST
    private static readonly HashSet<string> AnonymousWrites =
    [
        "AuthController.Login",
        "AuthController.Register",
        // Gia hạn phiên / đăng xuất: access token có thể đã hết hạn; bảo vệ bằng refresh token 256 bit dùng một lần (thu hồi cả họ khi dùng lại)
        "AuthController.Refresh",
        "AuthController.Logout",
        // s15: người chưa đăng nhập (quên mật khẩu) — bảo vệ bằng token một lần trong email + rate limit theo IP
        "AuthController.ForgotPassword",
        "AuthController.ResetPassword",
        "AuthController.VerifyEmail",
        // s15 đổi email: link trong email (mở trên thiết bị chưa đăng nhập), bảo vệ bằng token một lần
        "AuthController.ConfirmEmailChange",
        "AuthController.CancelEmailChange",
        "GhnWebhookController.ReceiveAsync",
        "EasyPostWebhookController.ReceiveAsync",
        "LalamoveWebhookController.ReceiveAsync",
        // P2: SePay — bảo vệ bằng API key hoặc chữ ký HMAC + timestamp, fail closed khi chưa cấu hình
        "SePayWebhookController.Receive",
        "LocationController.GetAllCountriesAsync",
        // s15v T3: đăng nhập bằng SĐT + OTP (rate limit Auth; xin mã trả cùng câu cho mọi SĐT)
        "PhoneLoginController.RequestCode",
        "PhoneLoginController.Login",
        // s15v DineIn 2d: khách quét QR tại bàn gửi yêu cầu gọi món (mã bàn 64 ký tự, rate limit GuestOrder, nhân viên xác nhận)
        "DineInGuestController.Request"
    ];

    private static IEnumerable<(Type Controller, MethodInfo Action)> Actions() =>
        typeof(GhnWebhookController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Select(m => (t, m)));

    private static bool IsWrite(MethodInfo m) =>
        m.GetCustomAttributes().Any(a => a is HttpPostAttribute or HttpPutAttribute or HttpDeleteAttribute or HttpPatchAttribute);

    [Fact]
    public void Every_write_endpoint_requires_authentication_unless_explicitly_allowed()
    {
        var open = Actions()
            .Where(x => IsWrite(x.Action))
            .Where(x => x.Action.GetCustomAttribute<AuthorizeAttribute>() == null &&
                        x.Controller.GetCustomAttribute<AuthorizeAttribute>() == null)
            .Select(x => $"{x.Controller.Name}.{x.Action.Name}")
            .Where(x => !AnonymousWrites.Contains(x))
            .OrderBy(x => x)
            .ToList();

        Assert.Empty(open);
    }

    [Theory]
    [InlineData("AttributeController")]
    [InlineData("BrandController")]
    [InlineData("ProductAttributeController")]
    [InlineData("ProductVariantSpecificationController")]
    public void Catalog_writes_are_admin_only(string controller)
    {
        var writes = Actions().Where(x => x.Controller.Name == controller && IsWrite(x.Action)).ToList();
        Assert.NotEmpty(writes);
        Assert.All(writes, x => Assert.Equal("Admin", x.Action.GetCustomAttribute<AuthorizeAttribute>()?.Roles));
    }

    private static async Task<int> AddCommentAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        var comment = new es.Comment { ProductId = 1, UserId = OwnerId, Content = "gốc", CreatedAt = DateTime.UtcNow };
        db.Set<es.Comment>().Add(comment);
        await db.SaveChangesAsync();
        db.Set<es.CommentImage>().Add(new es.CommentImage { CommentId = comment.Id, ImageUrl = "https://img.invalid/a.png", PublicId = "test/a" });
        await db.SaveChangesAsync();
        return comment.Id;
    }

    [Fact]
    public async Task Customers_cannot_edit_or_delete_someone_elses_comment_or_its_images()
    {
        await using var app = new AppHarness();
        var commentId = await AddCommentAsync(app);
        int imageId;
        await using (var db = app.CreateDbContext())
            imageId = (await db.Set<es.CommentImage>().AsNoTracking().SingleAsync(x => x.CommentId == commentId)).Id;
        var comments = (IServiceProvider sp) => sp.GetRequiredService<ICommentService>();

        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => comments(sp).UpdateComment(commentId, new UpdateCommentDto { Content = "bị sửa" })));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => comments(sp).AddCommentImages(commentId, new AddCommentImagesDto())));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => comments(sp).DeleteCommentImages(imageId)));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => comments(sp).DeleteComment(commentId)));

        await using (var db = app.CreateDbContext())
        {
            var comment = await db.Set<es.Comment>().AsNoTracking().SingleAsync(x => x.Id == commentId);
            Assert.Equal("gốc", comment.Content);
            Assert.True(await db.Set<es.CommentImage>().AnyAsync(x => x.Id == imageId));
        }

        // Chủ sở hữu sửa được; admin xóa được (kiểm duyệt)
        app.ActAs(OwnerId, "Customer");
        await app.RunAsync(sp => comments(sp).UpdateComment(commentId, new UpdateCommentDto { Content = "đã sửa" }));
        await using (var db = app.CreateDbContext())
            Assert.Equal("đã sửa", (await db.Set<es.Comment>().AsNoTracking().SingleAsync(x => x.Id == commentId)).Content);

        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => comments(sp).DeleteComment(commentId));
        await using (var db = app.CreateDbContext())
        {
            Assert.False(await db.Set<es.Comment>().AnyAsync(x => x.Id == commentId));
            Assert.False(await db.Set<es.CommentImage>().AnyAsync(x => x.Id == imageId));
            // File trên cloud xóa qua DB outbox
            Assert.True(await db.Set<ImageDeletionJob>().AnyAsync(x => x.PublicId == "test/a"));
        }
    }

    [Fact]
    public async Task Customers_cannot_change_someone_elses_rating_and_the_owner_change_is_saved()
    {
        await using var app = new AppHarness();
        int ratingId, productId;
        await using (var db = app.CreateDbContext())
        {
            // Đơn đã hoàn tất của chủ rating (điều kiện được đánh giá)
            var order = await db.Orders.Include(x => x.OrderItems).ThenInclude(x => x.ProductVariants)
                .FirstAsync(x => x.UserID == OwnerId && x.OrderItems.Any(i => !i.IsGift));
            order.OrderFulfillmentStatus = OrderFulfillmentStatus.Completed;
            productId = order.OrderItems.First(i => !i.IsGift).ProductVariants.ProductID;

            var rating = new es.Rating { UserID = OwnerId, ProductID = productId, Score = 2, CreatedAt = DateTime.UtcNow };
            db.Set<es.Rating>().Add(rating);
            await db.SaveChangesAsync();
            ratingId = rating.Id;
        }
        var ratings = (IServiceProvider sp) => sp.GetRequiredService<IRatingService>();

        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => ratings(sp).UpdateRating(ratingId, new UpdateRatingDto { Score = 1 })));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => ratings(sp).DeleteRating(ratingId)));

        app.ActAs(OwnerId, "Customer");
        await app.RunAsync(sp => ratings(sp).UpdateRating(ratingId, new UpdateRatingDto { Score = 5 }));

        await using var check = app.CreateDbContext();
        Assert.Equal(5, (await check.Set<es.Rating>().AsNoTracking().SingleAsync(x => x.Id == ratingId)).Score);
    }
}
