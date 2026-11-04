using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Chiến dịch (s15c): kiểm dữ liệu khi tạo/sửa, trùng tên 409, chi tiết không tồn tại 404, bật/tắt, gắn promotion,
// xóa campaign có ảnh + promotion (trước đây luôn 409 vì quan hệ ClientCascade, ảnh Cloudinary bị bỏ lại).
public class CampaignWorkflowTests
{
    private static es.Services.ICampaignService Campaigns(IServiceProvider sp) => sp.GetRequiredService<es.Services.ICampaignService>();

    private static IFormFile Image(string name) =>
        new FormFile(new MemoryStream(new byte[64]), 0, 64, "Image", name) { Headers = new HeaderDictionary(), ContentType = "image/jpeg" };

    private static CreateCampaignDto Dto(string title) => new()
    {
        Title = title,
        SummaryContent = "Giảm giá mùa thu",
        Description = "d",
        StartedAt = new DateTime(2026, 10, 1),
        EndedAt = new DateTime(2026, 10, 31)
    };

    [Fact]
    public async Task Create_and_update_validate_input_and_duplicates()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");

        var created = await app.RunAsync(sp => Campaigns(sp).CreateCampaign(Dto("Thu 2026")));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Campaigns(sp).CreateCampaign(Dto("Thu 2026"))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Campaigns(sp).CreateCampaign(Dto(" "))));
        var backwards = Dto("Ngược");
        (backwards.StartedAt, backwards.EndedAt) = (backwards.EndedAt, backwards.StartedAt);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Campaigns(sp).CreateCampaign(backwards)));

        int id;
        await using (var db = app.CreateDbContext())
            id = (await db.Set<es.Campaign>().SingleAsync(x => x.Title == "Thu 2026")).Id;
        Assert.NotNull(created);
        // Ngày tạo được ghi (trước đây 0001-01-01)
        Assert.True(created.CreatedAt > DateTime.UtcNow.AddMinutes(-5));

        // Mô tả bỏ trống khi tạo: lưu rỗng (trước: 500 vì cột NOT NULL)
        var noDescription = Dto("Đông 2026");
        noDescription.Description = null;
        var other = await app.RunAsync(sp => Campaigns(sp).CreateCampaign(noDescription));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Campaigns(sp).UpdateCampaign(id,
            new UpdateCampaignDto { Title = "Đông 2026", StartedAt = new DateTime(2026, 10, 1), EndedAt = new DateTime(2026, 10, 2) })));
        // Tiêu đề trống = giữ tiêu đề cũ; ngày ghi theo request
        await app.RunAsync(sp => Campaigns(sp).UpdateCampaign(id, new UpdateCampaignDto { StartedAt = new DateTime(2026, 11, 1), EndedAt = new DateTime(2026, 11, 30) }));
        var detail = await app.RunAsync(sp => Campaigns(sp).GetCampaignById(id));
        Assert.NotNull(detail);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Campaigns(sp).GetCampaignById(999_999)));
        Assert.NotNull(other);

        // Bật / tắt: trạng thái hiện tại lặp lại → 400
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Campaigns(sp).ActivateCampaign(id)));
        await app.RunAsync(sp => Campaigns(sp).DeactivateCampaign(id));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Campaigns(sp).DeactivateCampaign(id)));
        await app.RunAsync(sp => Campaigns(sp).ActivateCampaign(id));
    }

    [Fact]
    public async Task Deleting_a_campaign_removes_images_into_the_outbox_and_unlinks_promotions()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Campaigns(sp).CreateCampaign(Dto("Xóa thử")));

        int campaignId, promotionId, inactiveId;
        await using (var db = app.CreateDbContext())
        {
            campaignId = (await db.Set<es.Campaign>().SingleAsync(x => x.Title == "Xóa thử")).Id;
            var active = new es.Promotion { PromotionCode = "CAMP1", PromotionName = "Camp 1", IsActive = true, StartedAt = DateTime.UtcNow.AddDays(-1) };
            var inactive = new es.Promotion { PromotionCode = "CAMP2", PromotionName = "Camp 2", IsActive = false, StartedAt = DateTime.UtcNow.AddDays(-1) };
            db.AddRange(active, inactive);
            await db.SaveChangesAsync();
            (promotionId, inactiveId) = (active.Id, inactive.Id);
        }

        await app.RunAsync(sp => Campaigns(sp).AddPromotionToCampaign(campaignId, promotionId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Campaigns(sp).AddPromotionToCampaign(campaignId, promotionId)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Campaigns(sp).AddPromotionToCampaign(campaignId, inactiveId)));
        Assert.Single(await app.RunAsync(sp => Campaigns(sp).GetCampaignPromotions(campaignId)));
        await app.RunAsync(sp => Campaigns(sp).AddCampaignImage(campaignId, new AddCampaignImageDto { Image = Image("banner.jpg") }));

        string publicId;
        await using (var db = app.CreateDbContext())
            publicId = (await db.Set<es.CampaignImage>().SingleAsync(x => x.CampaignId == campaignId)).PublicId;

        await app.RunAsync(sp => Campaigns(sp).DeleteCampaign(campaignId));

        await using (var db = app.CreateDbContext())
        {
            Assert.False(await db.Set<es.Campaign>().AnyAsync(x => x.Id == campaignId));
            Assert.False(await db.Set<es.CampaignImage>().AnyAsync(x => x.CampaignId == campaignId));
            Assert.False(await db.Set<es.CampaignPromotion>().AnyAsync(x => x.CampaignId == campaignId));
            Assert.True(await db.Set<es.Promotion>().AnyAsync(x => x.Id == promotionId));   // promotion giữ nguyên
            Assert.True(await db.Set<ImageDeletionJob>().AnyAsync(x => x.PublicId == publicId));
        }
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Campaigns(sp).DeleteCampaign(campaignId)));
    }

    // s15i: xóa từng ảnh (ảnh của campaign khác 400, ảnh / campaign lạ 404, xóa → outbox), gỡ promotion khỏi campaign,
    // DB lỗi sau upload → xóa ảnh vừa lên cloud
    [Fact]
    public async Task Single_images_and_promotions_are_removed_from_their_own_campaign_only()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Campaigns(sp).CreateCampaign(Dto("Ảnh A")));
        await app.RunAsync(sp => Campaigns(sp).CreateCampaign(Dto("Ảnh B")));

        int a, b, promotionId;
        await using (var db = app.CreateDbContext())
        {
            a = (await db.Set<es.Campaign>().SingleAsync(x => x.Title == "Ảnh A")).Id;
            b = (await db.Set<es.Campaign>().SingleAsync(x => x.Title == "Ảnh B")).Id;
            var promotion = new es.Promotion { PromotionCode = "CAMPX", PromotionName = "Camp X", IsActive = true, StartedAt = DateTime.UtcNow.AddDays(-1) };
            db.Add(promotion);
            await db.SaveChangesAsync();
            promotionId = promotion.Id;
        }

        var uploaded = await app.RunAsync(sp => Campaigns(sp).AddCampaignImage(a, new AddCampaignImageDto { Image = Image("a.jpg") }));
        var imageId = Assert.Single(uploaded.Uploaded).CommentImageId;

        // s15s: chi tiết chiến dịch trả id + ảnh (trước: ImageUrls luôn null, không có id)
        var detail = await app.RunAsync(sp => Campaigns(sp).GetCampaignById(a));
        Assert.Equal(a, detail.CampaignId);
        Assert.Equal(imageId, Assert.Single(detail.Images).ImageId);
        Assert.Equal(detail.Images[0].ImageUrl, Assert.Single(detail.ImageUrls!));

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Campaigns(sp).DeleteCampaignImage(b, imageId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Campaigns(sp).DeleteCampaignImage(a, 999_999)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Campaigns(sp).DeleteCampaignImage(999_999, imageId)));
        await app.RunAsync(sp => Campaigns(sp).DeleteCampaignImage(a, imageId));

        await using (var db = app.CreateDbContext())
        {
            Assert.False(await db.Set<es.CampaignImage>().AnyAsync(x => x.Id == imageId));
            Assert.Equal(uploaded.Uploaded[0].PublicId, (await db.Set<ImageDeletionJob>().SingleAsync()).PublicId);
        }

        // DB lỗi sau khi upload: ảnh vừa upload bị xóa khỏi cloud, không để file mồ côi
        app.SaveFailure.FailNextSave = true;
        await Assert.ThrowsAsync<DbUpdateException>(() => app.RunAsync(sp => Campaigns(sp).AddCampaignImage(a, new AddCampaignImageDto { Image = Image("b.jpg") })));
        Assert.Single(app.Storage.Deleted);

        await app.RunAsync(sp => Campaigns(sp).AddPromotionToCampaign(a, promotionId));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Campaigns(sp).RemovePromotionFromCampaign(b, promotionId)));
        await app.RunAsync(sp => Campaigns(sp).RemovePromotionFromCampaign(a, promotionId));
        Assert.Empty(await app.RunAsync(sp => Campaigns(sp).GetCampaignPromotions(a)));
    }
}
