using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15k (user duyệt 2026-10-22: C + A + B, "có sẵn mẫu phổ biến, admin chọn hoặc tự nhập"): mẫu lý do của nhân viên,
// bộ mặc định chèn lúc khởi động, lý do bắt buộc khi Admin từ chối yêu cầu hủy, nhãn tiếng Việt của các lý do enum.
public class ReasonTemplateWorkflowTests
{
    private const int AdminId = 1;
    private const int CustomerId = 3;

    private static IReasonTemplateService Reasons(IServiceProvider sp) => sp.GetRequiredService<IReasonTemplateService>();

    private static async Task<int> SeedDefaultsAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return await DefaultReasonTemplates.SeedAsync(db, DateTime.UtcNow);
    }

    private static async Task<ReasonTemplateDto> FirstAsync(AppHarness app, ReasonPurpose purpose) =>
        (await app.RunAsync(sp => Reasons(sp).QueryAsync(purpose, activeOnly: true))).First();

    [Fact]
    public async Task Defaults_are_added_once_per_purpose_and_never_over_what_the_admin_kept()
    {
        await using var app = new AppHarness();

        Assert.True(await SeedDefaultsAsync(app) > 20);
        Assert.Equal(0, await SeedDefaultsAsync(app));

        var all = await app.RunAsync(sp => Reasons(sp).QueryAsync(null, activeOnly: false));
        Assert.All(Enum.GetValues<ReasonPurpose>(), p => Assert.Contains(all, x => x.Purpose == p));
        Assert.All(all, x => Assert.True(x.Text.Length <= ReasonPurposes.MaxLength(x.Purpose)));
        await using (var db = app.CreateDbContext())
        {
            Assert.True(await db.Set<ReportReasonTemplate>().CountAsync(x => x.ReportTargetId == (int)ReportTargetType.Comment) >= 3);
            Assert.True(await db.Set<ReportReasonTemplate>().CountAsync(x => x.ReportTargetId == (int)ReportTargetType.Product) >= 3);

            // Admin tắt hết mẫu của một nơi dùng (không xóa) → khởi động lại không thêm lại
            await db.Set<ReasonTemplate>().Where(x => x.Purpose == ReasonPurpose.AccountLock).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
        }
        Assert.Equal(0, await SeedDefaultsAsync(app));
        Assert.Empty(await app.RunAsync(sp => Reasons(sp).QueryAsync(ReasonPurpose.AccountLock, activeOnly: true)));
    }

    [Fact]
    public async Task Admin_manages_templates_and_the_resolver_prefers_typed_text_over_the_chosen_template()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");

        var created = await app.RunAsync(sp => Reasons(sp).CreateAsync(new SaveReasonTemplateDto
            { Purpose = ReasonPurpose.AfterSaleReject, Title = " Thiếu hóa đơn ", Text = " Yêu cầu chưa kèm hóa đơn mua hàng. ", SortOrder = 3 }));
        Assert.Equal(("Thiếu hóa đơn", "Yêu cầu chưa kèm hóa đơn mua hàng.", "Từ chối yêu cầu đổi / trả"), (created.Title, created.Text, created.PurposeLabel));

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Reasons(sp).CreateAsync(new SaveReasonTemplateDto { Purpose = (ReasonPurpose)99, Title = "x", Text = "x" })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Reasons(sp).CreateAsync(new SaveReasonTemplateDto
            { Purpose = ReasonPurpose.InventoryAdjust, Title = "Dài", Text = new string('x', 101) })));   // ô lý do tồn kho tối đa 100
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Reasons(sp).CreateAsync(new SaveReasonTemplateDto
            { Purpose = ReasonPurpose.AfterSaleReject, Title = "Thiếu hóa đơn", Text = "khác" })));

        int id = created.ReasonTemplateId;
        Task<string?> Resolve(ReasonPurpose purpose, ReasonInput? input, bool required = true) => app.RunAsync(sp => Reasons(sp).ResolveAsync(purpose, input, required));

        Assert.Equal("Yêu cầu chưa kèm hóa đơn mua hàng.", await Resolve(ReasonPurpose.AfterSaleReject, new ReasonInput(id, null)));
        Assert.Equal("Thiếu hóa đơn VAT", await Resolve(ReasonPurpose.AfterSaleReject, new ReasonInput(id, "  Thiếu hóa đơn VAT ")));
        Assert.Equal("tự gõ", await Resolve(ReasonPurpose.AfterSaleReject, "tự gõ"));
        Assert.Null(await Resolve(ReasonPurpose.AfterSaleReject, null, required: false));
        await Assert.ThrowsAsync<BadRequestException>(() => Resolve(ReasonPurpose.AfterSaleReject, new ReasonInput(null, "  ")));
        await Assert.ThrowsAsync<BadRequestException>(() => Resolve(ReasonPurpose.AccountLock, new ReasonInput(id, null)));   // mẫu của thao tác khác
        await Assert.ThrowsAsync<NotFoundException>(() => Resolve(ReasonPurpose.AfterSaleReject, new ReasonInput(999_999, null)));
        await Assert.ThrowsAsync<BadRequestException>(() => Resolve(ReasonPurpose.InventoryAdjust, new string('x', 101)));

        await app.RunAsync(sp => Reasons(sp).UpdateAsync(id, new SaveReasonTemplateDto
            { Purpose = ReasonPurpose.AfterSaleReject, Title = "Thiếu hóa đơn", Text = "Vui lòng gửi kèm hóa đơn.", SortOrder = 1 }));
        await app.RunAsync(sp => Reasons(sp).SetActiveAsync(id, false));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Reasons(sp).SetActiveAsync(id, false)));
        await Assert.ThrowsAsync<BadRequestException>(() => Resolve(ReasonPurpose.AfterSaleReject, new ReasonInput(id, null)));   // mẫu đã tắt
        Assert.Empty(await app.RunAsync(sp => Reasons(sp).QueryAsync(ReasonPurpose.AfterSaleReject, activeOnly: true)));

        await app.RunAsync(sp => Reasons(sp).DeleteAsync(id));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Reasons(sp).GetAsync(id)));
    }

    // C: Admin từ chối yêu cầu hủy phải có lý do (mẫu hoặc tự nhập); khách thấy trong yêu cầu và trong thông báo
    [Fact]
    public async Task Rejecting_a_cancel_request_requires_a_reason_the_customer_sees()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var app = r.App;
        await SeedDefaultsAsync(app);
        app.Carrier.CreatesOrdersAtPurchase = true;
        var rates = await app.RunAsync(sp => sp.GetRequiredService<IPackingService>().GetRatesAsync(r.ShipmentId, default));
        await app.RunAsync(sp => sp.GetRequiredService<IPackingService>().BuyLabelAsync(
            r.ShipmentId, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId, default));

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>().CancelOrderRequestAsync(r.OrderId, new CancelOrderRequestDto { Content = "đổi ý" }));

        await app.ActAsAdminOperatorAsync(AdminId);
        var request = Assert.Single(await app.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>().GetAllCancelRequestAsync()));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            sp.GetRequiredService<ICancelRequestService>().RejectCancelRequest(request.CancellationRequestId, new ReasonInput(null, " "))));

        var template = await FirstAsync(app, ReasonPurpose.CancelRequestReject);
        await app.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>().RejectCancelRequest(
            request.CancellationRequestId, new ReasonInput(template.ReasonTemplateId, null)));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

        app.ActAs(CustomerId, "Customer");
        var mine = Assert.Single(await app.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>().GetMyCancelRequests()));
        Assert.Equal((CancellationRequestStates.Rejected, template.Text), (mine.CancellationRequestState, mine.RejectReason));
        Assert.NotNull(mine.RejectedAt);

        await using var db = app.CreateDbContext();
        var notice = await db.UserNotifications.AsNoTracking().Include(x => x.Notification)
            .SingleAsync(x => x.UserId == CustomerId && x.Notification.NotificationType == NotificationTypes.CancelRequestRejected);
        Assert.Contains(template.Text, notice.Notification.Message);
    }

    // B nối vào các thao tác khác: chọn mẫu (lưu chữ của mẫu) hoặc tự nhập
    [Fact]
    public async Task Staff_actions_store_the_text_of_the_chosen_template()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await SeedDefaultsAsync(app);
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId, approve: false);

        app.ActAs(AdminId, "Admin");
        var afterSaleReason = await FirstAsync(app, ReasonPurpose.AfterSaleReject);
        var rejected = await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().RejectAfterSalesRequestAsync(
            afterSaleId, new ReasonInput(afterSaleReason.ReasonTemplateId, null), default));
        Assert.Equal(afterSaleReason.Text, rejected.ResolutionNote);

        var adjust = await FirstAsync(app, ReasonPurpose.InventoryAdjust);
        await app.RunAsync(sp => sp.GetRequiredService<IInventoryService>().AdjustStockAsync(new AdjustInventoryDto
            { ProductVariantID = 1, WarehouseID = 1, AdjustProductQuantity = 1, ReasonTemplateId = adjust.ReasonTemplateId }));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IInventoryService>().AdjustStockAsync(
            new AdjustInventoryDto { ProductVariantID = 1, WarehouseID = 1, AdjustProductQuantity = 1 })));

        var lockReason = await FirstAsync(app, ReasonPurpose.AccountLock);
        await app.RunAsync(sp => sp.GetRequiredService<IAccountStatusService>().LockAsync(2, new ReasonInput(lockReason.ReasonTemplateId, null)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IAccountStatusService>().LockAsync(2, new ReasonInput(null, null))));

        await using var db = app.CreateDbContext();
        Assert.True(await db.Set<InventoryTransaction>().AnyAsync(x => x.Reason == adjust.Text));
        Assert.Equal(lockReason.Text, (await db.Set<es.User>().AsNoTracking().SingleAsync(x => x.Id == 2)).LockReason);
    }

    // A: mọi giá trị enum có nhãn tiếng Việt riêng; kết quả kiểm hàng theo InspectionValidator
    [Fact]
    public void Reason_options_label_every_enum_value_and_follow_the_inspection_rule()
    {
        foreach (var kind in ReasonCatalog.Kinds)
        {
            var options = ReasonCatalog.Options(kind)!;
            Assert.NotEmpty(options);
            Assert.All(options, x => Assert.NotEqual(x.Name, x.Label));
        }

        Assert.Equal(Enum.GetValues<CancellationReasons>().Length, ReasonCatalog.Options("cancel-request")!.Count);
        Assert.True(ReasonCatalog.Options("cancel-request")!.Single(x => x.Name == "Other").RequiresNote);
        var inspection = ReasonCatalog.Options("inspection")!;
        Assert.DoesNotContain(inspection, x => x.Name == "None");
        Assert.Equal("accept", inspection.Single(x => x.Name == nameof(InspectionReason.ProductConditionAcceptable)).Outcome);
        Assert.Equal("reject", inspection.Single(x => x.Name == nameof(InspectionReason.UsedProduct)).Outcome);
        Assert.Null(ReasonCatalog.Options("unknown"));
    }
}
