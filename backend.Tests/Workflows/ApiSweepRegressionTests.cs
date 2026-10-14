using backend.Tests.Infrastructure;
using es;
using es.Services;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Lỗi tìm thấy bằng sweep GET toàn bộ API trên app chạy thật (session 7).
public class ApiSweepRegressionTests
{
    [Fact]
    public async Task Reports_of_a_user_without_reports_is_an_empty_list_not_a_500()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");

        var result = await app.RunAsync(sp => sp.GetRequiredService<IReportService>().GetReportsByUserIdAsync(3));

        Assert.Equal(3, result.UserId);
        Assert.Equal("minh", result.UserName);
        Assert.Empty(result.UserReports);
    }

    [Fact]
    public async Task Missing_specifications_are_not_found_errors()
    {
        await using var app = new AppHarness();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            app.RunAsync(sp => sp.GetRequiredService<IProductAttributeService>().GetByIdAsync(1, 999)));
    }

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(-3, 5, 1, 5)]
    [InlineData(1, 100_000, 1, QueryableExtensions.MaxPageSize)]
    public async Task Paging_parameters_from_clients_are_clamped(int page, int pageSize, int expectedPage, int expectedSize)
    {
        using var db = new SqliteTestDb();
        await using var context = db.CreateContext();

        var result = await context.Countries.AsQueryable().ToPagedResultAsync(page, pageSize);

        Assert.Equal(expectedPage, result.CurrentPage);
        Assert.Equal(expectedSize, result.PageSize);
        Assert.Equal(expectedSize, result.Items.Count);
        Assert.Equal(250, result.TotalItems);
    }

    // GET list không có tham số: trước đây 415 (DTO bind từ body), rồi NRE (Search null) và mặc định
    // chỉ trả bản ghi IsActive = false
    [Fact]
    public async Task Campaign_and_promotion_lists_work_without_parameters_and_do_not_hide_active_records()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
        {
            db.Set<Campaign>().Add(new Campaign { Title = "Active", SummaryContent = "s", Description = "d", IsActive = true, StartedAt = DateTime.UtcNow, EndedAt = DateTime.UtcNow.AddDays(1) });
            db.Set<Campaign>().Add(new Campaign { Title = "Inactive", SummaryContent = "s", Description = "d", IsActive = false, StartedAt = DateTime.UtcNow, EndedAt = DateTime.UtcNow.AddDays(1) });
            await db.SaveChangesAsync();
        }

        var all = await app.RunAsync(sp => sp.GetRequiredService<ICampaignService>().GetAllCampaigns(new QueryCampaignDto()));
        var active = await app.RunAsync(sp => sp.GetRequiredService<ICampaignService>().GetAllCampaigns(new QueryCampaignDto { IsActive = true }));

        Assert.Equal(2, all.TotalItems);
        Assert.Equal("Active", Assert.Single(active.Items).Title);
        await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().GetAllPromotions(new QueryPromotionDto()));
    }
}
