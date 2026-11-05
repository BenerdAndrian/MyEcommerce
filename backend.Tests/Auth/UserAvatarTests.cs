using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Auth;

// 2026-11-05: ảnh đại diện tự đổi / gỡ. Ảnh cũ hẹn xóa qua outbox (cùng transaction), đóng tài khoản cũng hẹn xóa ảnh.
public class UserAvatarTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;

    private static IUserAvatarService Avatars(IServiceProvider sp) => sp.GetRequiredService<IUserAvatarService>();

    private static IFormFile Png(int size = 12, string type = "image/png") =>
        new FormFile(new MemoryStream(new byte[size]), 0, size, "file", "me.png") { Headers = new HeaderDictionary(), ContentType = type };

    private static async Task<List<string>> PendingDeletionsAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<ImageDeletionJob>().AsNoTracking().Select(x => x.PublicId).ToListAsync();
    }

    [Fact]
    public void Size_rule()
    {
        Assert.Null(UserAvatarRules.Validate(1_000, 2_000));
        Assert.Equal("Chọn một ảnh.", UserAvatarRules.Validate(0, 2_000));
        Assert.Equal("Ảnh đại diện tối đa 2 MB.", UserAvatarRules.Validate(2 * 1024 * 1024 + 1, 2 * 1024 * 1024));
    }

    [Fact]
    public async Task Avatar_is_set_replaced_and_removed_with_old_images_queued_for_deletion()
    {
        await using var app = new AppHarness();
        app.ActAs(CustomerId, "Customer");

        var first = await app.RunAsync(sp => Avatars(sp).SetMineAsync(Png()));
        Assert.StartsWith("https://img.invalid/Avatars/", first.AvatarUrl);
        string firstPublicId;
        await using (var db = app.CreateDbContext())
            firstPublicId = (await db.Set<es.User>().AsNoTracking().SingleAsync(x => x.Id == CustomerId)).AvatarPublicId!;
        Assert.Empty(await PendingDeletionsAsync(app));

        // Thay ảnh: ảnh cũ vào hàng đợi xóa, ảnh mới hiện ngay
        var second = await app.RunAsync(sp => Avatars(sp).SetMineAsync(Png()));
        Assert.NotEqual(first.AvatarUrl, second.AvatarUrl);
        Assert.Equal([firstPublicId], await PendingDeletionsAsync(app));

        // Sai loại / quá lớn → 400, không đổi gì
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Avatars(sp).SetMineAsync(Png(type: "image/svg+xml"))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Avatars(sp).SetMineAsync(Png(size: 3 * 1024 * 1024))));
        Assert.Equal(second.AvatarUrl, (await app.RunAsync(sp => sp.GetRequiredService<IUserService>().GetUserById(CustomerId))).AvatarUrl);

        // Gỡ: ảnh hiện tại vào hàng đợi; gỡ lần nữa không tạo thêm việc
        var removed = await app.RunAsync(sp => Avatars(sp).RemoveMineAsync());
        Assert.Null(removed.AvatarUrl);
        Assert.Equal(2, (await PendingDeletionsAsync(app)).Count);
        await app.RunAsync(sp => Avatars(sp).RemoveMineAsync());
        Assert.Equal(2, (await PendingDeletionsAsync(app)).Count);
    }

    [Fact]
    public async Task Closing_the_account_queues_the_avatar_for_deletion()
    {
        await using var app = new AppHarness();
        int userId;
        await using (var db = app.CreateDbContext())
        {
            var role = await db.Set<es.Role>().SingleAsync(x => x.RoleName == "Customer");
            var user = new es.User
            {
                UserName = "avatar_close", Email = "avatar_close@example.com", HashedPassword = PasswordHashing.Hash("Pass-word-1!"),
                RoleID = role.Id, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
            };
            db.Add(user);
            await db.SaveChangesAsync();
            userId = user.Id;
        }
        app.ActAs(userId, "Customer");
        await app.RunAsync(sp => Avatars(sp).SetMineAsync(Png()));

        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IAccountStatusService>().CloseAccountAsync(userId));

        await using (var db = app.CreateDbContext())
        {
            var closed = await db.Set<es.User>().AsNoTracking().SingleAsync(x => x.Id == userId);
            Assert.Null(closed.AvatarUrl);
            Assert.Null(closed.AvatarPublicId);
        }
        Assert.Single(await PendingDeletionsAsync(app));
    }
}
