using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15o: danh sách yêu cầu đổi/trả (Admin + khách). Tìm bằng số = mã yêu cầu hoặc mã đơn (trước đây phần tìm theo số là
// Union của query với chính nó → gõ mã không bao giờ ra), tìm chữ trong ghi chú, lọc loại, sắp xếp, khách chỉ thấy của mình.
public class AfterSaleListQueryTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;

    private static IAfterSalesService AfterSales(IServiceProvider sp) => sp.GetRequiredService<IAfterSalesService>();

    [Fact]
    public async Task Requests_are_found_by_request_id_order_id_note_and_type()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        Assert.NotEqual(afterSaleId, orderId);

        await app.ActAsAdminOperatorAsync(1);
        Task<PagedResult<AfterSalesDto>> All(AfterSalesQueryDto q) => app.RunAsync(sp => AfterSales(sp).GetAllAfterSalesAsync(q, default));

        Assert.Equal(afterSaleId, Assert.Single((await All(new() { Search = afterSaleId.ToString() })).Items).AfterSaleId);
        Assert.Equal(afterSaleId, Assert.Single((await All(new() { Search = $" {orderId} " })).Items).AfterSaleId);
        Assert.Empty((await All(new() { Search = "999999" })).Items);
        Assert.Empty((await All(new() { Search = "không có ghi chú này" })).Items);
        Assert.Single((await All(new() { AfterSaleType = AfterSaleType.Return })).Items);
        Assert.Empty((await All(new() { AfterSaleType = AfterSaleType.Exchange })).Items);
        // Lọc trạng thái (màn quản trị: tab Chờ duyệt / Đang xử lý): helper đã duyệt → Approved
        Assert.Single((await All(new() { Statuses = [AfterSaleRequestStatus.Approved] })).Items);
        Assert.Single((await All(new() { Statuses = [AfterSaleRequestStatus.Approved, AfterSaleRequestStatus.Pending] })).Items);
        Assert.Empty((await All(new() { Statuses = [AfterSaleRequestStatus.Pending, AfterSaleRequestStatus.Completed] })).Items);
        Assert.Single((await All(new() { Statuses = [] })).Items);
        foreach (var sort in new[] { "id", "orderId", "requestedAt", "inspectedAt", "afterSaleType", "inspectionStatus", "status", "khác" })
            Assert.Single((await All(new() { SortBy = sort, Descending = true })).Items);

        // Khách: của mình tìm theo mã đơn được; khách khác không thấy
        app.ActAs(CustomerId, "Customer");
        var mine = await app.RunAsync(sp => AfterSales(sp).GetMyAfterSalesAsync(new() { Search = orderId.ToString() }, default));
        Assert.Equal(afterSaleId, Assert.Single(mine.Items).AfterSaleId);
        app.ActAs(OtherCustomerId, "Customer");
        Assert.Empty((await app.RunAsync(sp => AfterSales(sp).GetMyAfterSalesAsync(new() { Search = orderId.ToString() }, default))).Items);
    }

    [Fact]
    public async Task Exchange_detail_names_the_returned_and_replacement_products()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);
        await app.ActAsAdminOperatorAsync(1);
        var detail = await app.RunAsync(sp => AfterSales(sp).GetAfterSalesByIdAsync(afterSaleId, default));

        await using var db = app.CreateDbContext();
        var variant = await db.ProductVariants.AsNoTracking().Include(x => x.Product).SingleAsync(x => x.Id == 3);
        Assert.Equal(variant.SKU, detail.AfterSaleExchangeItems.Sku);
        Assert.Equal(variant.Product.ProductName, detail.AfterSaleExchangeItems.ProductName);

        // Hàng trả cũng có tên + SKU (nhân viên kho không đọc được đơn của Admin)
        var returned = await db.ProductVariants.AsNoTracking().Include(x => x.Product)
            .SingleAsync(x => x.Id == detail.AfterSaleItems.ProductVariantId);
        Assert.Equal(returned.SKU, detail.AfterSaleItems.Sku);
        Assert.Equal(returned.Product.ProductName, detail.AfterSaleItems.ProductName);
    }
}
