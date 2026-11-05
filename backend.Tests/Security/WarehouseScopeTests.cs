using Ecommerce.Application.Interfaces.Services;
using backend.Tests.Infrastructure;
using backend.Tests.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Security;

// D2, quy tắc tách bạch (user duyệt 2026-10-15):
// - Admin: quản trị toàn cục + XEM packing/after-sale mọi kho; KHÔNG vận hành kho.
// - Warehouse: vận hành (và xem) chỉ ở kho được phân công (UserWarehouses).
// - Admin + Warehouse: quản trị toàn cục, nhưng vận hành kho vẫn chỉ ở kho được phân công.
// Đổi orderId/warehouseId/shipmentId/afterSaleId sang kho khác → 403/404, kể cả gọi thẳng theo shipmentId.
public class WarehouseScopeTests
{
    private const int CustomerId = 3;     // chủ đơn
    private const int SellerId = 2;       // token mang role "Seller" đã gỡ (s13): role không được cấp quyền → bị từ chối
    private const int StaffA = 10;        // Warehouse, kho 1 (kho giao đơn trong fixture)
    private const int StaffB = 11;        // Warehouse, kho 2
    private const int StaffNone = 12;     // Warehouse, chưa được phân kho
    private const int AdminWarehouse = 13; // Admin (chính) + Warehouse (bổ sung), chỉ kho 2
    private const int PureAdmin = 14;     // Admin, không có role Warehouse

    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();
    private static IAfterSalesService AfterSales(IServiceProvider sp) => sp.GetRequiredService<IAfterSalesService>();
    private static IAfterSaleLogisticsService Logistics(IServiceProvider sp) => sp.GetRequiredService<IAfterSaleLogisticsService>();
    private static IWarehouseStaffService Staff(IServiceProvider sp) => sp.GetRequiredService<IWarehouseStaffService>();
    private static IUserRoleService Roles(IServiceProvider sp) => sp.GetRequiredService<IUserRoleService>();

    private static void AsPureAdmin(AppHarness app) => app.ActAs(PureAdmin, "Admin");
    private static void AsAdminWarehouse(AppHarness app) => app.ActAs(AdminWarehouse, "Admin", "Warehouse");
    private static void AsStaff(AppHarness app, int userId) => app.ActAs(userId, "Warehouse");

    private static async Task<(AppHarness App, int OrderId, int ShipmentId)> SetupAsync()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();

        await using (var db = app.CreateDbContext())
        {
            foreach (var (id, roleId) in new[] { (StaffA, 4), (StaffB, 4), (StaffNone, 4), (AdminWarehouse, 1), (PureAdmin, 1) })
            {
                db.Users.Add(new es.User
                {
                    Id = id,
                    UserName = $"u{id}",
                    Email = $"u{id}@shop.invalid",
                    HashedPassword = PasswordHashing.DisabledPasswordMarker,
                    RoleID = roleId,
                    // Role vận hành chỉ gán cho email đã xác thực (quy tắc C, s15)
                    EmailConfirmedAt = DateTime.UtcNow
                });
            }
            await db.SaveChangesAsync();
        }

        AsPureAdmin(app);
        await app.RunAsync(sp => Roles(sp).AddAsync(AdminWarehouse, "Warehouse"));
        await app.RunAsync(sp => Staff(sp).AssignAsync(StaffA, 1));
        await app.RunAsync(sp => Staff(sp).AssignAsync(StaffB, 2));
        await app.RunAsync(sp => Staff(sp).AssignAsync(AdminWarehouse, 2));

        var shipmentId = (await app.RunAsync(sp => Packing(sp).GetShipmentsAsync(orderId, 1, default))).Single().ShipmentId;
        return (app, orderId, shipmentId);
    }

    // Thao tác vận hành (ghi) trên kho 1 của fixture. Shipment đã có label nên lỗi nghiệp vụ là bình thường;
    // điều cần kiểm là có/không bị chặn vì phạm vi kho (ForbiddenException).
    private static List<Func<IServiceProvider, Task>> OperateOnWarehouse1(int orderId, int shipmentId) =>
    [
        sp => Packing(sp).CreateShipmentAsync(orderId, 1, default),
        sp => Packing(sp).UpdateShipmentAsync(shipmentId, new UpdateShipmentRequest(), default),
        sp => Packing(sp).DeleteShipmentAsync(shipmentId, default),
        sp => Packing(sp).ConfirmPackingShipmentAsync(shipmentId, default),
        sp => Packing(sp).CreateParcelAsync(shipmentId, new CreateParcelRequest { CreateParcelItems = [new CreateParcelItem()] }, default),
        sp => Packing(sp).GetRatesAsync(shipmentId, default),
        sp => Packing(sp).SelectShippingRateAsync(shipmentId, "rate", default),
        sp => Packing(sp).BuyLabelAsync(shipmentId, "rate", default),
        sp => Packing(sp).ReconcileLabelPurchaseAsync(shipmentId, default),
    ];

    private static List<Func<IServiceProvider, Task>> ViewWarehouse1(int orderId, int shipmentId) =>
    [
        sp => Packing(sp).GetPackingDetailAsync(orderId, 1, default),
        sp => Packing(sp).GetShipmentsAsync(orderId, 1, default),
        sp => Packing(sp).GetShipmentsNeedReplacementAsync(1, default),
        sp => Packing(sp).EnsureShipmentScopeAsync(orderId, 1, shipmentId, default),
        sp => Packing(sp).GetShipmentAsync(shipmentId, default),
        sp => Packing(sp).GetParcelsAsync(shipmentId, default),
    ];

    private static async Task AssertForbiddenAsync(AppHarness app, IEnumerable<Func<IServiceProvider, Task>> actions)
    {
        foreach (var action in actions)
            await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(action));
    }

    private static async Task AssertNotForbiddenAsync(AppHarness app, IEnumerable<Func<IServiceProvider, Task>> actions)
    {
        foreach (var action in actions)
        {
            var error = await Record.ExceptionAsync(() => app.RunAsync(action));
            Assert.False(error is ForbiddenException, error?.Message);
        }
    }

    [Fact]
    public async Task Pure_admin_views_every_warehouse_but_cannot_operate_any()
    {
        var (app, orderId, shipmentId) = await SetupAsync();
        await using var _ = app;

        AsPureAdmin(app);
        await AssertNotForbiddenAsync(app, ViewWarehouse1(orderId, shipmentId));
        await AssertForbiddenAsync(app, OperateOnWarehouse1(orderId, shipmentId));

        // Có dòng phân công nhưng token không có role Warehouse → vẫn không vận hành được
        await using (var db = app.CreateDbContext())
        {
            db.Set<UserWarehouse>().Add(new UserWarehouse { UserId = PureAdmin, WarehouseId = 1, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        await AssertForbiddenAsync(app, OperateOnWarehouse1(orderId, shipmentId));
    }

    [Fact]
    public async Task Admin_with_warehouse_role_operates_only_where_assigned()
    {
        var (app, orderId, shipmentId) = await SetupAsync();
        await using var _ = app;

        // Admin + Warehouse phân công kho 2: xem kho 1 (quyền Admin), không vận hành kho 1
        AsAdminWarehouse(app);
        await AssertNotForbiddenAsync(app, ViewWarehouse1(orderId, shipmentId));
        await AssertForbiddenAsync(app, OperateOnWarehouse1(orderId, shipmentId));

        // Được phân công thêm kho 1 → vận hành được (phân công đọc DB, có hiệu lực ngay)
        AsPureAdmin(app);
        await app.RunAsync(sp => Staff(sp).AssignAsync(AdminWarehouse, 1));
        AsAdminWarehouse(app);
        await AssertNotForbiddenAsync(app, OperateOnWarehouse1(orderId, shipmentId));
    }

    [Fact]
    public async Task Warehouse_staff_are_limited_to_their_assigned_warehouses()
    {
        var (app, orderId, shipmentId) = await SetupAsync();
        await using var _ = app;

        // Kho 1: xem + vận hành
        AsStaff(app, StaffA);
        await AssertNotForbiddenAsync(app, ViewWarehouse1(orderId, shipmentId));
        await AssertNotForbiddenAsync(app, OperateOnWarehouse1(orderId, shipmentId));

        // Kho 2 thao tác trên kho 1: 403 cả xem lẫn vận hành
        AsStaff(app, StaffB);
        await AssertForbiddenAsync(app, ViewWarehouse1(orderId, shipmentId));
        await AssertForbiddenAsync(app, OperateOnWarehouse1(orderId, shipmentId));

        // Đổi warehouseId trên route sang kho của mình nhưng giữ shipmentId kho 1 → shipment không thuộc route
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Packing(sp).EnsureShipmentScopeAsync(orderId, 2, shipmentId, default)));

        // Chưa phân kho / khách hàng / Seller → 403
        foreach (var act in new Action[] { () => AsStaff(app, StaffNone), () => app.ActAs(CustomerId, "Customer"), () => app.ActAs(SellerId, "Seller") })
        {
            act();
            await AssertForbiddenAsync(app, ViewWarehouse1(orderId, shipmentId));
            await AssertForbiddenAsync(app, OperateOnWarehouse1(orderId, shipmentId));
        }
    }

    [Fact]
    public async Task After_sales_follow_view_and_operate_scopes()
    {
        var (app, orderId, _) = await SetupAsync();
        await using var __ = app;

        int orderItemId;
        await using (var db = app.CreateDbContext())
            orderItemId = (await db.OrderItems.AsNoTracking().SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1)).Id;

        app.ActAs(CustomerId, "Customer");
        var request = await app.RunAsync(sp => AfterSales(sp).CreateReturnRequestAsync(new ReturnRequestModel
        {
            OrderId = orderId,
            OrderItemId = orderItemId,
            ProductVariantId = 1,
            Quantity = 1,
            Reason = ReturnReason.SpoiledProduct,
            PickUpAddressId = 1,
            ImageFiles = []
        }, default));
        var id = request.AfterSaleId;

        // Duyệt yêu cầu = quyền quản trị: Admin đơn thuần làm được
        AsPureAdmin(app);
        await app.RunAsync(sp => AfterSales(sp).ApproveAfterSalesRequestAsync(id, default));

        Task<int> ListCount() => app.RunAsync(async sp => (await AfterSales(sp).GetAllAfterSalesAsync(new AfterSalesQueryDto(), default)).Items.Count);
        Task Detail() => app.RunAsync(sp => AfterSales(sp).GetAfterSalesByIdAsync(id, default));
        Task View() => app.RunAsync(sp => Logistics(sp).GetAsync(id, default));
        Task Prepare() => app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(id, default));
        Task Receive() => app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(id, "đã nhận", default));
        Task Inspect() => app.RunAsync(sp => AfterSales(sp).ApproveInspection(id, "đạt"));

        // Danh sách / chi tiết / logistics: Admin, Admin+Warehouse (quyền Admin), kho 1 thấy; kho 2, chưa phân kho không thấy
        foreach (var act in new Action[] { () => AsPureAdmin(app), () => AsAdminWarehouse(app), () => AsStaff(app, StaffA) })
        {
            act();
            Assert.Equal(1, await ListCount());
            await Detail();
            await View();
        }
        foreach (var act in new Action[] { () => AsStaff(app, StaffB), () => AsStaff(app, StaffNone) })
        {
            act();
            Assert.Equal(0, await ListCount());
            await Assert.ThrowsAsync<NotFoundException>(Detail);
            await Assert.ThrowsAsync<ForbiddenException>(View);
        }

        // Lỗ hổng cũ: mọi role khác Customer (vd. Seller) đọc được chi tiết yêu cầu bất kỳ bằng cách đổi id
        app.ActAs(SellerId, "Seller");
        await Assert.ThrowsAsync<NotFoundException>(Detail);
        // Chủ yêu cầu vẫn xem được
        app.ActAs(CustomerId, "Customer");
        await Detail();
        await View();

        // Vận hành (tạo vận đơn trả): Admin đơn thuần, Admin+Warehouse kho 2, kho 2 → 403; kho 1 làm được
        foreach (var act in new Action[] { () => AsPureAdmin(app), () => AsAdminWarehouse(app), () => AsStaff(app, StaffB) })
        {
            act();
            await Assert.ThrowsAsync<ForbiddenException>(Prepare);
        }
        AsStaff(app, StaffA);
        Assert.Equal(1, (await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(id, default))).ReceivingWarehouseId);

        // Nhận hàng trả + kiểm định: chỉ nhân viên vận hành kho nhận (kho 1)
        foreach (var act in new Action[] { () => AsPureAdmin(app), () => AsAdminWarehouse(app), () => AsStaff(app, StaffB) })
        {
            act();
            await Assert.ThrowsAsync<ForbiddenException>(Receive);
        }
        AsStaff(app, StaffA);
        await Receive();

        foreach (var act in new Action[] { () => AsPureAdmin(app), () => AsAdminWarehouse(app), () => AsStaff(app, StaffB) })
        {
            act();
            await Assert.ThrowsAsync<ForbiddenException>(Inspect);
            await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => AfterSales(sp).RejectInspection(id, "x", InspectionReason.CustomerDamage)));
        }
        AsStaff(app, StaffA);
        await Inspect();

        await using var check = app.CreateDbContext();
        var afterSale = await check.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal(InspectionStatus.Approved, afterSale.InspectionStatus);
        Assert.Equal(StaffA, afterSale.ReturnReceivedByUserId);
    }

    [Fact]
    public async Task Assignment_requires_the_warehouse_role_and_unassigning_revokes_access()
    {
        var (app, orderId, shipmentId) = await SetupAsync();
        await using var _ = app;

        AsPureAdmin(app);
        // Chỉ tài khoản có role Warehouse (chính hoặc bổ sung) mới được phân công
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Staff(sp).AssignAsync(CustomerId, 1)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Staff(sp).AssignAsync(PureAdmin, 1)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Staff(sp).AssignAsync(StaffA, 999)));

        // Idempotent; Admin không tự được gán kho nào
        await app.RunAsync(sp => Staff(sp).AssignAsync(StaffA, 1));
        Assert.Equal([StaffA], (await app.RunAsync(sp => Staff(sp).GetAsync(1, null))).Select(x => x.UserId).Where(x => x != 1).ToList());
        Assert.Empty(await app.RunAsync(sp => Staff(sp).GetAsync(null, PureAdmin)));

        await app.RunAsync(sp => Staff(sp).UnassignAsync(StaffA, 1));
        AsStaff(app, StaffA);
        await AssertForbiddenAsync(app, ViewWarehouse1(orderId, shipmentId));
        await AssertForbiddenAsync(app, OperateOnWarehouse1(orderId, shipmentId));

        // Gỡ role Warehouse khỏi Admin+Warehouse: token mới chỉ còn Admin → hết quyền vận hành dù còn phân công
        AsPureAdmin(app);
        await app.RunAsync(sp => Staff(sp).AssignAsync(AdminWarehouse, 1));
        await app.RunAsync(sp => Roles(sp).RemoveAsync(AdminWarehouse, "Warehouse"));
        Assert.Equal(["Admin"], (await app.RunAsync(sp => Roles(sp).GetAsync(AdminWarehouse))).Roles);
        app.ActAs(AdminWarehouse, "Admin");
        await AssertForbiddenAsync(app, OperateOnWarehouse1(orderId, shipmentId));
    }

    // Hành trình hãng của một kiện giao trên màn kho: nhân viên kho của kho đó xem được (mới nhất trước, gồm cả dòng sự
    // cố khách không thấy); nhân viên kho khác 403; shipment không thuộc kho trên route 404
    [Fact]
    public async Task Warehouse_staff_read_carrier_tracking_of_their_own_shipments_only()
    {
        var (app, orderId, shipmentId) = await SetupAsync();
        await using var _app = app;
        await using (var db = app.CreateDbContext())
        {
            db.Set<ShipmentTrackingEvent>().AddRange(
                new ShipmentTrackingEvent { OrderWarehouseShipmentId = shipmentId, status = ShipmentStatus.PickUpScheduled, Description = "GHN: picking", OccuredAt = new DateTime(2030, 1, 1, 8, 0, 0, DateTimeKind.Utc), TrackingCode = "T1" },
                new ShipmentTrackingEvent { OrderWarehouseShipmentId = shipmentId, status = ShipmentStatus.Exception, Description = "GHN: damage", OccuredAt = new DateTime(2030, 1, 1, 9, 0, 0, DateTimeKind.Utc), TrackingCode = "T1" });
            await db.SaveChangesAsync();
        }

        Task<Microsoft.AspNetCore.Mvc.IActionResult> Read(int warehouseId) => app.RunAsync(sp =>
            new Ecommerce.API.Controllers.WarehousePackingController(Packing(sp), sp.GetRequiredService<IShipmentTrackingService>())
                .GetShipmentTracking(orderId, warehouseId, shipmentId, default));

        AsStaff(app, StaffA);
        var ok = Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(await Read(1));
        var events = Assert.IsType<List<ShipmentTrackingEventDto>>(ok.Value);
        Assert.Equal("GHN: damage", events[0].Description);
        Assert.Contains(events, x => x.Description == "GHN: picking");
        Assert.True(events.Zip(events.Skip(1)).All(p => p.First.OccuredAt >= p.Second.OccuredAt));

        AsStaff(app, StaffB);
        await Assert.ThrowsAsync<ForbiddenException>(() => Read(1));
        await Assert.ThrowsAsync<NotFoundException>(() => Read(2));
    }

    // Bộ lọc kho của nhân viên (GET api/warehouse/my-warehouses): Admin thấy mọi kho, nhân viên chỉ kho được phân công,
    // chưa phân kho → rỗng; Admin kiêm Warehouse vẫn thấy mọi kho (xem toàn cục)
    [Fact]
    public async Task My_warehouses_follow_the_view_scope()
    {
        var (app, _, _) = await SetupAsync();
        await using var _app = app;
        int allWarehouses;
        await using (var db = app.CreateDbContext())
            allWarehouses = await db.Set<Warehouse>().CountAsync();

        AsPureAdmin(app);
        Assert.Equal(allWarehouses, (await app.RunAsync(sp => Staff(sp).GetMineAsync(default))).Count);
        AsAdminWarehouse(app);
        Assert.Equal(allWarehouses, (await app.RunAsync(sp => Staff(sp).GetMineAsync(default))).Count);
        AsStaff(app, StaffA);
        Assert.Equal([1], (await app.RunAsync(sp => Staff(sp).GetMineAsync(default))).Select(x => x.WarehouseId));
        AsStaff(app, StaffNone);
        Assert.Empty(await app.RunAsync(sp => Staff(sp).GetMineAsync(default)));

        var roles = typeof(MyWarehousesController)
            .GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>().Single().Roles;
        Assert.Equal("Admin,Warehouse", roles);
    }

    [Fact]
    public void Role_and_staff_management_endpoints_are_admin_only()
    {
        foreach (var controller in new[] { typeof(WarehouseStaffController), typeof(UserRolesController) })
        {
            var attribute = controller
                .GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true)
                .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
                .Single();
            Assert.Equal("Admin", attribute.Roles);
        }
    }
}
