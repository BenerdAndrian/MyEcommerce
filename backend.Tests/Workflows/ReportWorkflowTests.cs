using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// R1 (user s13): khách báo cáo bình luận/sản phẩm, shop (Admin) báo cáo bình luận; một report đang chờ cho mỗi đối
// tượng, mỗi người báo cáo một lần; Admin chấp nhận (bình luận tự ẩn) / từ chối; thông báo cho Admin, người báo cáo,
// tác giả bình luận bị ẩn.
public class ReportWorkflowTests
{
    private const int AuthorId = 3;      // khách đã mua, viết bình luận
    private const int OtherCustomerId = 2;
    private const int AdminId = 1;

    private static IReportService Reports(IServiceProvider sp) => sp.GetRequiredService<IReportService>();

    private static async Task<List<(int UserId, NotificationTypes Type)>> InboxAsync(AppHarness app)
    {
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using var db = app.CreateDbContext();
        return (await db.UserNotifications.AsNoTracking().Include(x => x.Notification).ToListAsync())
            .Select(x => (x.UserId, x.Notification.NotificationType)).ToList();
    }

    [Fact]
    public async Task Reports_are_grouped_per_target_and_accepting_a_comment_report_hides_it_and_notifies()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        int productId, otherTemplateId;
        await using (var db = app.CreateDbContext())
        {
            productId = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId && !x.IsGift).Select(x => x.ProductVariants.ProductID).FirstAsync();
            var productReason = new ReportReasonTemplate { ReportTargetId = (int)ReportTargetType.Product, ReportTitle = "Mô tả sai", Message = "m" };
            db.Set<ReportReasonTemplate>().Add(productReason);
            await db.SaveChangesAsync();
            otherTemplateId = productReason.Id;
        }

        app.ActAs(AuthorId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(orderId));
        await app.RunAsync(sp => sp.GetRequiredService<ICommentService>().CreateComment(productId, new CreateCommentDto { Content = "quảng cáo spam" }));
        var commentId = (await app.RunAsync(sp => sp.GetRequiredService<ICommentService>().GetCommentsByProductId(productId))).Single().CommentId;
        CreateReportDto ReportComment(string? note = "spam", int? template = null) =>
            new() { TargetType = ReportTargetType.Comment, TargetId = commentId, Data = note, ReportReasonTemplateId = template };

        // Không tự báo cáo bình luận của mình; phải có lý do; lý do phải đúng loại đối tượng
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Reports(sp).CreateAsync(ReportComment())));
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Reports(sp).CreateAsync(ReportComment(note: null))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Reports(sp).CreateAsync(ReportComment(template: otherTemplateId))));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Reports(sp).CreateAsync(
            new CreateReportDto { TargetType = ReportTargetType.Comment, TargetId = 999_999, Data = "x" })));

        // Khách khác + shop báo cáo cùng bình luận → một report, hai người báo cáo; báo cáo lại → 409
        var reportId = await app.RunAsync(sp => Reports(sp).CreateAsync(ReportComment()));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Reports(sp).CreateAsync(ReportComment())));
        app.ActAs(AdminId, "Admin");
        Assert.Equal(reportId, await app.RunAsync(sp => Reports(sp).CreateAsync(ReportComment("shop: spam"))));
        var detail = await app.RunAsync(sp => Reports(sp).GetByIdAsync(reportId));
        Assert.Equal((2, ReportStatus.Pending), (detail.ReporterCount, detail.Status));

        // Sản phẩm: chỉ khách báo cáo (shop không tự báo cáo sản phẩm của mình)
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Reports(sp).CreateAsync(
            new CreateReportDto { TargetType = ReportTargetType.Product, TargetId = productId, Data = "x" })));
        app.ActAs(OtherCustomerId, "Customer");
        var productReportId = await app.RunAsync(sp => Reports(sp).CreateAsync(
            new CreateReportDto { TargetType = ReportTargetType.Product, TargetId = productId, ReportReasonTemplateId = otherTemplateId }));
        Assert.Equal(2, (await app.RunAsync(sp => Reports(sp).GetMyReportsAsync(new QueryReportDto()))).TotalItems);

        // Admin được báo một lần cho mỗi report mới (người báo cáo thứ hai không báo lại)
        var inbox = await InboxAsync(app);
        Assert.Equal(2, inbox.Count(x => x == (AdminId, NotificationTypes.ReportCreated)));

        // Chấp nhận → bình luận ẩn, người báo cáo + tác giả được báo; xử lý lại → 400
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => Reports(sp).AcceptAsync(reportId, "vi phạm"));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Reports(sp).RejectAsync(reportId, null)));
        Assert.Empty(await app.RunAsync(sp => sp.GetRequiredService<ICommentService>().GetCommentsByProductId(productId)));
        var resolved = await app.RunAsync(sp => Reports(sp).GetByIdAsync(reportId));
        Assert.Equal((ReportStatus.Accepted, "vi phạm", AdminId), (resolved.Status, resolved.ResolutionNote, resolved.ResolvedByUserId));
        // Màn hình admin hiện tên nhân viên xử lý (chi tiết + danh sách); khách xem report của mình không nhận tên nhân viên
        var adminName = await TestFixtures.UserNameAsync(app, AdminId);
        Assert.Equal(adminName, resolved.ResolvedByUserName);
        var adminList = await app.RunAsync(sp => Reports(sp).QueryReportAsync(new QueryReportDto()));
        Assert.Equal(adminName, adminList.Items.Single(x => x.ReportId == reportId).ResolvedByUserName);
        app.ActAs(OtherCustomerId, "Customer");
        var mine = await app.RunAsync(sp => Reports(sp).GetMyReportsAsync(new QueryReportDto()));
        Assert.Null(mine.Items.Single(x => x.ReportId == reportId).ResolvedByUserName);
        app.ActAs(AdminId, "Admin");

        await app.RunAsync(sp => Reports(sp).RejectAsync(productReportId, "không vi phạm"));

        inbox = await InboxAsync(app);
        Assert.Contains((OtherCustomerId, NotificationTypes.ReportResolved), inbox);
        Assert.Contains((AdminId, NotificationTypes.ReportResolved), inbox);
        Assert.Contains((AuthorId, NotificationTypes.CommentHidden), inbox);
        Assert.Equal(3, inbox.Count(x => x.Type == NotificationTypes.ReportResolved));   // 2 cho bình luận + 1 cho sản phẩm
    }

    [Fact]
    public async Task A_reporter_can_withdraw_a_pending_report_and_the_last_withdrawal_removes_it()
    {
        await using var app = new AppHarness();
        app.ActAs(OtherCustomerId, "Customer");
        var reportId = await app.RunAsync(sp => Reports(sp).CreateAsync(
            new CreateReportDto { TargetType = ReportTargetType.Product, TargetId = 1, Data = "ảnh sai" }));

        app.ActAs(AuthorId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Reports(sp).DeleteMyReportAsync(reportId)));

        app.ActAs(OtherCustomerId, "Customer");
        await app.RunAsync(sp => Reports(sp).DeleteMyReportAsync(reportId));
        await using var db = app.CreateDbContext();
        Assert.False(await db.Set<Report>().AnyAsync(x => x.Id == reportId));
    }

    // s15i: mẫu lý do báo cáo lọc theo loại đối tượng (khách chọn lý do có sẵn)
    [Fact]
    public async Task Reason_templates_are_listed_per_target_type()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
        {
            db.Set<ReportReasonTemplate>().AddRange(
                new ReportReasonTemplate { ReportTargetId = (int)ReportTargetType.Product, ReportTitle = "Mô tả sai", Message = "m1" },
                new ReportReasonTemplate { ReportTargetId = (int)ReportTargetType.Comment, ReportTitle = "Spam", Message = "m2" });
            await db.SaveChangesAsync();
        }

        var product = await app.RunAsync(sp => Reports(sp).GetReasonTemplatesAsync((int)ReportTargetType.Product));
        Assert.Equal("Mô tả sai", Assert.Single(product).ReportTitle);
        Assert.Equal("Spam", Assert.Single(await app.RunAsync(sp => Reports(sp).GetReasonTemplatesAsync((int)ReportTargetType.Comment))).ReportTitle);
        Assert.Empty(await app.RunAsync(sp => Reports(sp).GetReasonTemplatesAsync(999)));
    }
}
