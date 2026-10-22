using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15k (user duyệt 2026-10-22): Admin quản lý mẫu lý do báo cáo. Khách chỉ thấy mẫu đang bật theo thứ tự; mẫu tắt
// không chọn được; mẫu đã được dùng không xóa / không đổi loại đối tượng (chỉ tắt). Sản phẩm seed id 1.
public class ReportReasonTemplateAdminTests
{
    private const int ProductId = 1;
    private const int CustomerId = 3;

    private static IReportReasonTemplateService Templates(IServiceProvider sp) => sp.GetRequiredService<IReportReasonTemplateService>();
    private static IReportService Reports(IServiceProvider sp) => sp.GetRequiredService<IReportService>();

    private static SaveReportReasonTemplateDto Dto(string title, ReportTargetType target = ReportTargetType.Product, int sort = 0, bool active = true) =>
        new() { ReportTargetId = (int)target, ReportTitle = title, Message = title + " — chi tiết", SortOrder = sort, IsActive = active };

    [Fact]
    public async Task Admin_builds_the_list_customers_see_only_active_ones_in_order()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");

        var fake = await app.RunAsync(sp => Templates(sp).CreateAsync(Dto(" Hàng giả ", sort: 2)));
        Assert.Equal(("Hàng giả", "Sản phẩm", true), (fake.ReportTitle, fake.ReportTargetName, fake.IsActive));
        await app.RunAsync(sp => Templates(sp).CreateAsync(Dto("Mô tả sai", sort: 1)));
        await app.RunAsync(sp => Templates(sp).CreateAsync(Dto("Giá ảo", active: false)));
        await app.RunAsync(sp => Templates(sp).CreateAsync(Dto("Spam", ReportTargetType.Comment)));

        // Kiểm đầu vào: loại đối tượng lạ, thiếu chữ, trùng tiêu đề trong cùng loại (khác loại thì được)
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Templates(sp).CreateAsync(new SaveReportReasonTemplateDto { ReportTargetId = 99, ReportTitle = "x", Message = "x" })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Templates(sp).CreateAsync(new SaveReportReasonTemplateDto { ReportTargetId = 2, ReportTitle = " ", Message = "x" })));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Templates(sp).CreateAsync(Dto("Hàng giả"))));
        await app.RunAsync(sp => Templates(sp).CreateAsync(Dto("Hàng giả", ReportTargetType.Comment)));

        Assert.Equal(5, (await app.RunAsync(sp => Templates(sp).QueryAsync(null, activeOnly: false))).Count);
        Assert.Equal(2, (await app.RunAsync(sp => Templates(sp).QueryAsync((int)ReportTargetType.Comment, activeOnly: true))).Count);

        app.ActAs(CustomerId, "Customer");
        var forProducts = await app.RunAsync(sp => Reports(sp).GetReasonTemplatesAsync((int)ReportTargetType.Product));
        Assert.Equal(["Mô tả sai", "Hàng giả"], forProducts.Select(x => x.ReportTitle));
    }

    [Fact]
    public async Task Used_templates_are_deactivated_not_deleted_and_inactive_ones_cannot_be_chosen()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var used = await app.RunAsync(sp => Templates(sp).CreateAsync(Dto("Hàng giả")));
        var unused = await app.RunAsync(sp => Templates(sp).CreateAsync(Dto("Thừa")));

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => Reports(sp).CreateAsync(new CreateReportDto
            { TargetType = ReportTargetType.Product, TargetId = ProductId, ReportReasonTemplateId = used.ReportReasonTemplateId }));

        app.ActAs(1, "Admin");
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Templates(sp).DeleteAsync(used.ReportReasonTemplateId)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Templates(sp).UpdateAsync(used.ReportReasonTemplateId, Dto("Hàng giả", ReportTargetType.Comment))));
        var renamed = await app.RunAsync(sp => Templates(sp).UpdateAsync(used.ReportReasonTemplateId, Dto("Hàng giả / nhái", sort: 5)));
        Assert.Equal(("Hàng giả / nhái", 5), (renamed.ReportTitle, renamed.SortOrder));

        await app.RunAsync(sp => Templates(sp).SetActiveAsync(used.ReportReasonTemplateId, false));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Templates(sp).SetActiveAsync(used.ReportReasonTemplateId, false)));

        // Khách khác không chọn được lý do đã tắt
        app.ActAs(2, "Customer");
        var error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Reports(sp).CreateAsync(new CreateReportDto
            { TargetType = ReportTargetType.Product, TargetId = ProductId, ReportReasonTemplateId = used.ReportReasonTemplateId })));
        Assert.Contains("không còn", error.Message);

        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Templates(sp).SetActiveAsync(used.ReportReasonTemplateId, true));
        await app.RunAsync(sp => Templates(sp).DeleteAsync(unused.ReportReasonTemplateId));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Templates(sp).GetAsync(unused.ReportReasonTemplateId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Templates(sp).UpdateAsync(999_999, Dto("x"))));

        await using var db = app.CreateDbContext();
        Assert.True(await db.Set<ReportReasonTemplate>().AnyAsync(x => x.Id == used.ReportReasonTemplateId && x.IsActive));
    }
}
