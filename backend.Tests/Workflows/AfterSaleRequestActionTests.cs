using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15l coverage AfterSales: khách hủy yêu cầu đổi/trả đang chờ (của người khác = 404, đã xử lý = 400), Admin ghi nhận
// khách đã bàn giao hàng trả (thời điểm tương lai 400), Admin đóng yêu cầu khách không gửi trả.
public class AfterSaleRequestActionTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;

    private static IAfterSalesService AfterSales(IServiceProvider sp) => sp.GetRequiredService<IAfterSalesService>();

    private static async Task<AfterSaleRequestStatus> StatusAsync(AppHarness app, int afterSaleId)
    {
        await using var db = app.CreateDbContext();
        return (await db.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == afterSaleId)).AfterSaleRequestStatus;
    }

    [Fact]
    public async Task Customer_cancels_only_their_own_pending_request()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId, approve: false);

        app.ActAs(2, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => AfterSales(sp).CancelAfterSalesRequestAsync(afterSaleId, default)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => AfterSales(sp).CancelAfterSalesRequestAsync(999_999, default)));

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => AfterSales(sp).CancelAfterSalesRequestAsync(afterSaleId, default));
        Assert.Equal(AfterSaleRequestStatus.Cancelled, await StatusAsync(app, afterSaleId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => AfterSales(sp).CancelAfterSalesRequestAsync(afterSaleId, default)));
    }

    [Fact]
    public async Task Admin_records_the_hand_over_or_closes_a_request_whose_goods_never_came_back()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);

        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            AfterSales(sp).MarkReturnHandedOverAsync(afterSaleId, DateTime.UtcNow.AddHours(2), "tương lai", default)));
        var handed = await app.RunAsync(sp =>
            AfterSales(sp).MarkReturnHandedOverAsync(afterSaleId, DateTime.SpecifyKind(DateTime.UtcNow.AddHours(-1), DateTimeKind.Unspecified), "khách gửi bưu cục", default));
        Assert.Equal("khách gửi bưu cục", handed.ResolutionNote);
        // Gọi lại với mốc muộn hơn: giữ mốc sớm nhất và ghi chú cũ
        var again = await app.RunAsync(sp =>
            AfterSales(sp).MarkReturnHandedOverAsync(afterSaleId, DateTime.UtcNow.AddMinutes(-5), "lần 2", default));
        Assert.Equal("khách gửi bưu cục", again.ResolutionNote);

        // Yêu cầu khác (còn chờ hàng) không về: Admin đóng
        var (app2, orderId2) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var __ = app2;
        var second = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app2, orderId2);
        app2.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app2.RunAsync(sp => AfterSales(sp).CloseNotReturnedAsync(second, "chưa quá hạn", default)));
        await using (var db = app2.CreateDbContext())
        {
            var row = await db.Set<AfterSales>().SingleAsync(x => x.Id == second);
            row.ReturnHandoverDeadline = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        }
        var closed = await app2.RunAsync(sp => AfterSales(sp).CloseNotReturnedAsync(second, "Khách không gửi trả hàng", default));
        Assert.Equal(AfterSaleRequestStatus.ClosedNotReturned, closed.AfterSaleRequestStatus);
        await Assert.ThrowsAsync<NotFoundException>(() => app2.RunAsync(sp => AfterSales(sp).CloseNotReturnedAsync(999_999, "x", default)));
    }
}
