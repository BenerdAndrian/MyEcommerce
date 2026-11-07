using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Chặn sai của đổi / trả (nhánh lỗi chưa có test, đo độ phủ 2026-11-07): yêu cầu trên đơn của người khác, số lượng sai,
// địa chỉ nhận hàng đổi của người khác, kiểm định hai lần, hoàn tiền khi chưa kiểm định đạt / cho yêu cầu đổi hàng.
// Mỗi lần bị chặn: không tạo thêm yêu cầu / nghĩa vụ hoàn.
public class AfterSaleGuardTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;
    private const int AdminId = 1;

    private static IAfterSalesService AfterSales(IServiceProvider sp) => sp.GetRequiredService<IAfterSalesService>();

    private static async Task<int> OrderItemIdAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        return (await db.OrderItems.AsNoTracking().SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1)).Id;
    }

    private static ReturnRequestModel Return(int orderId, int orderItemId, int quantity) => new()
    {
        OrderId = orderId,
        OrderItemId = orderItemId,
        ProductVariantId = 1,
        Quantity = quantity,
        Reason = ReturnReason.SpoiledProduct,
        PickUpAddressId = 1,
        ImageFiles = []
    };

    private static async Task<int> AfterSaleCountAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<AfterSales>().CountAsync();
    }

    private static async Task<int> RefundObligationCountAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<PaymentRefund>().CountAsync();
    }

    [Fact]
    public async Task Requests_on_someone_elses_order_or_with_a_wrong_quantity_are_refused_without_creating_anything()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var orderItemId = await OrderItemIdAsync(app, orderId);
        int bought;
        await using (var db = app.CreateDbContext())
            bought = (await db.OrderItems.AsNoTracking().SingleAsync(x => x.Id == orderItemId)).Quantity;
        var before = await AfterSaleCountAsync(app);

        // Khách khác: không trả / đổi được hàng của đơn không thuộc về mình
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            app.RunAsync(sp => AfterSales(sp).CreateReturnRequestAsync(Return(orderId, orderItemId, 1), default)));

        // Chủ đơn: số lượng 0 / vượt số đã mua; đổi vượt số đã mua; đổi sang hàng không tồn tại
        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => AfterSales(sp).CreateReturnRequestAsync(Return(orderId, orderItemId, 0), default)));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => AfterSales(sp).CreateReturnRequestAsync(Return(orderId, orderItemId, bought + 1), default)));

        ExchangeRequestModel Exchange(int quantity, int toVariant) => new()
        {
            ProductExchangeFrom = new ProductExchangeFrom { OrderId = orderId, ProductVariantId = 1, Quantity = quantity },
            ProductExchangeTo = new ProductExchangeTo { ProductVariantId = toVariant, Quantity = 1, AddOns = [] },
            Reason = ExchangeReason.MindChange,
            PickUpAddressId = 1,
            DeliveryAddressId = 2,
            ImageFiles = []
        };
        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => AfterSales(sp).CreateExchangeRequestAsync(Exchange(0, 5), default)));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => AfterSales(sp).CreateExchangeRequestAsync(Exchange(bought + 1, 5), default)));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            app.RunAsync(sp => AfterSales(sp).CreateExchangeRequestAsync(Exchange(1, 999_999), default)));

        Assert.Equal(before, await AfterSaleCountAsync(app));
    }

    [Fact]
    public async Task Another_customer_cannot_set_the_replacement_address_or_see_the_request()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var exchangeId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);

        // Không có quyền → 404 như không tồn tại (không lộ id hợp lệ)
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() =>
            app.RunAsync(sp => AfterSales(sp).SetReplacementDeliveryAddressAsync(exchangeId, 1, null, default)));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            app.RunAsync(sp => AfterSales(sp).GetAfterSalesByIdAsync(exchangeId, default)));

        // Chủ yêu cầu dùng địa chỉ của người khác → bị chặn
        int othersAddress;
        await using (var db = app.CreateDbContext())
        {
            var copy = await db.Set<UserAddress>().AsNoTracking().FirstAsync(x => x.UserId == CustomerId);
            copy.Id = 0;
            copy.UserId = OtherCustomerId;
            db.Add(copy);
            await db.SaveChangesAsync();
            othersAddress = copy.Id;
        }
        app.ActAs(CustomerId, "Customer");
        var refused = await Assert.ThrowsAnyAsync<Exception>(() =>
            app.RunAsync(sp => AfterSales(sp).SetReplacementDeliveryAddressAsync(exchangeId, othersAddress, null, default)));
        Assert.Contains("không có quyền", refused.Message);
        Assert.NotNull(await app.RunAsync(sp => AfterSales(sp).GetAfterSalesByIdAsync(exchangeId, default)));
    }

    [Fact]
    public async Task Inspection_happens_once_and_refunds_need_an_approved_return()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var returnId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);

        // Chưa nhận / chưa kiểm định: không ghi nghĩa vụ hoàn
        await app.ActAsAdminOperatorAsync(AdminId);
        var refundsBefore = await RefundObligationCountAsync(app);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => AfterSales(sp).RefundToUser(returnId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => AfterSales(sp).RefundToUser(999_999)));
        Assert.Equal(refundsBefore, await RefundObligationCountAsync(app));

        await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(app, returnId);
        await app.RunAsync(sp => AfterSales(sp).ApproveInspection(returnId, "đạt"));

        // Kiểm định lần hai (đạt hoặc không đạt) → 400, kết quả đầu giữ nguyên
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => AfterSales(sp).ApproveInspection(returnId, "lại")));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => AfterSales(sp).RejectInspection(returnId, "đổi ý", InspectionReason.CustomerDamage)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => AfterSales(sp).ApproveInspection(999_999, null)));
        await using (var db = app.CreateDbContext())
            Assert.Equal(InspectionStatus.Approved, (await db.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == returnId)).InspectionStatus);

        // Ghi nghĩa vụ hoàn hai lần → vẫn một nghĩa vụ cho yêu cầu này
        await app.RunAsync(sp => AfterSales(sp).RefundToUser(returnId));
        await app.RunAsync(sp => AfterSales(sp).RefundToUser(returnId));
        await using (var db = app.CreateDbContext())
            Assert.Single(await db.Set<PaymentRefund>().AsNoTracking().Where(x => x.AfterSaleId == returnId).ToListAsync());
    }

    [Fact]
    public async Task An_exchange_is_never_refunded_through_the_return_refund()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await ExchangeShippingTests.SetPayerAsync(app, ExchangeShippingPayer.Shop);   // test về hoàn tiền, không về phí ship
        var exchangeId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);
        await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(app, exchangeId);
        await app.RunAsync(sp => AfterSales(sp).ApproveInspection(exchangeId, "đạt"));

        var before = await RefundObligationCountAsync(app);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => AfterSales(sp).RefundToUser(exchangeId)));
        Assert.Equal(before, await RefundObligationCountAsync(app));
    }

    // 2026-11-07 (xem giao diện + user duyệt lưu riêng tư): ảnh minh chứng hiện cho khách, Admin / kho; lưu kho riêng tư,
    // chỉ trả link ký có hạn (không URL công khai); file sai / quá số ảnh bị chặn trước khi tạo yêu cầu
    [Fact]
    public async Task Evidence_photos_are_private_and_returned_as_expiring_links_to_the_owner_and_staff()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var orderItemId = await OrderItemIdAsync(app, orderId);
        IFormFile Photo(string name, string type = "image/jpeg") =>
            new FormFile(new MemoryStream([255, 216, 255, 224, 0, 16, 74, 70, 73, 70, 0, 1]), 0, 12, "ImageFiles", name)
                { Headers = new HeaderDictionary(), ContentType = type };
        var before = await AfterSaleCountAsync(app);

        // File không phải ảnh thật / quá 5 ảnh → 400, không tạo yêu cầu, không tải gì lên
        app.ActAs(CustomerId, "Customer");
        var bad = Return(orderId, orderItemId, 1);
        bad.ImageFiles = [Photo("gia.png", "image/png")];
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => AfterSales(sp).CreateReturnRequestAsync(bad, default)));
        bad.ImageFiles = Enumerable.Range(1, 6).Select(i => Photo($"loi-{i}.jpg")).ToList();
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => AfterSales(sp).CreateReturnRequestAsync(bad, default)));
        Assert.Equal(before, await AfterSaleCountAsync(app));
        Assert.Empty(app.Documents.Stored);

        var request = Return(orderId, orderItemId, 1);
        request.ImageFiles = [Photo("loi-1.jpg"), Photo("loi-2.jpg")];
        var created = await app.RunAsync(sp => AfterSales(sp).CreateReturnRequestAsync(request, default));
        Assert.Equal(2, app.Documents.Stored.Count);

        await using (var db = app.CreateDbContext())
        {
            var rows = await db.Set<AfterSaleImages>().AsNoTracking().Where(x => x.AfterSaleId == created.AfterSaleId).ToListAsync();
            Assert.All(rows, x => Assert.Equal(("", "authenticated"), (x.ImageUrl, x.DeliveryType)));   // không URL công khai
        }

        var mine = await app.RunAsync(sp => AfterSales(sp).GetAfterSalesByIdAsync(created.AfterSaleId, default));
        Assert.Equal(2, mine.ImageUrls.Count);
        Assert.All(mine.ImageUrls, url => Assert.Contains("expires=", url));                       // link ký có hạn
        Assert.All(app.Documents.Stored.Keys, id => Assert.Contains(mine.ImageUrls, url => url.Contains(id)));

        await app.ActAsAdminOperatorAsync(AdminId);
        Assert.Equal(2, (await app.RunAsync(sp => AfterSales(sp).GetAfterSalesByIdAsync(created.AfterSaleId, default))).ImageUrls.Count);

        // Yêu cầu không có ảnh → danh sách rỗng (không null)
        var plain = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId, approve: false);
        Assert.Empty((await app.RunAsync(sp => AfterSales(sp).GetAfterSalesByIdAsync(plain, default))).ImageUrls);
    }
}
