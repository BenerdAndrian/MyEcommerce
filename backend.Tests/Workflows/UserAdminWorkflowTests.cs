using backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15i coverage Users: danh mục role, chi tiết user, sửa user (trùng email / tên đăng nhập 409, khách chỉ sửa chính
// mình, không tự đổi role, không đổi email ở đây), handler loyalty chỉ phản ứng với sự kiện "hoàn tất".
// Seed: user 1 admin, 2 customer02, 3 minh (Customer).
public class UserAdminWorkflowTests
{
    private static IUserService Users(IServiceProvider sp) => sp.GetRequiredService<IUserService>();

    [Fact]
    public async Task Role_catalog_lists_the_three_roles_and_unknown_ids_are_404()
    {
        await using var app = new AppHarness();

        var all = await app.RunAsync(sp => sp.GetRequiredService<IRoleService>().GetRoles());
        Assert.Contains(all, x => x.RoleName == "Admin");
        Assert.Contains(all, x => x.RoleName == "Customer");
        Assert.Contains(all, x => x.RoleName == "Warehouse");
        Assert.Equal("Admin", (await app.RunAsync(sp => sp.GetRequiredService<IRoleService>().GetRoleById(1))).RoleName);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => sp.GetRequiredService<IRoleService>().GetRoleById(999)));
    }

    // Khách tự sửa họ tên (PATCH api/User/me): chỉ hồ sơ của chính mình, chuẩn hóa khoảng trắng, rỗng = bỏ tên, quá dài 400
    [Fact]
    public async Task Customers_edit_their_own_name_with_the_shared_name_rule()
    {
        await using var app = new AppHarness();
        app.ActAs(3, "Customer");

        var me = await app.RunAsync(sp => Users(sp).UpdateMyProfileAsync(new UpdateMyProfileDto { FullName = "  Nguyễn   Văn  Minh " }));
        Assert.Equal(3, me.UserID);
        Assert.Equal("Nguyễn Văn Minh", me.FullName);
        Assert.Contains("Customer", me.Roles);
        Assert.Null((await app.RunAsync(sp => Users(sp).GetUserById(2))).FullName);

        Assert.Null((await app.RunAsync(sp => Users(sp).UpdateMyProfileAsync(new UpdateMyProfileDto { FullName = "   " }))).FullName);
        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => Users(sp).UpdateMyProfileAsync(new UpdateMyProfileDto { FullName = new string('a', CustomerNameRules.MaxLength + 1) })));
    }

    [Fact]
    public async Task Users_edit_only_themselves_without_role_or_email_changes_and_names_stay_unique()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var minh = await app.RunAsync(sp => Users(sp).GetUserById(3));
        Assert.Equal("minh", minh.UserName);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Users(sp).GetUserById(999_999)));

        UpdateUserDto Dto(string userName, string email, int roleId = 3) => new() { UserName = userName, Email = email, RoleID = roleId };

        // Trùng của người khác → 409
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Users(sp).UpdateUserById(3, Dto("minh", "customer02@gmail.com"))));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Users(sp).UpdateUserById(3, Dto("customer02", minh.Email))));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Users(sp).UpdateUserById(999_999, Dto("x", "x@example.invalid"))));

        app.ActAs(3, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Users(sp).UpdateUserById(2, Dto("customer02", "customer02@gmail.com"))));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Users(sp).UpdateUserById(3, Dto("minh", minh.Email, roleId: 1))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Users(sp).UpdateUserById(3, Dto("minh", "moi@example.invalid"))));

        var renamed = await app.RunAsync(sp => Users(sp).UpdateUserById(3, Dto("minh2", minh.Email)));
        Assert.Equal("minh2", renamed.UserName);
    }

    private sealed class RecordingLoyalty : ILoyaltyService
    {
        public List<string> Calls { get; } = [];
        public Task AwardForOrderAsync(int orderId, CancellationToken cancellationToken = default) { Calls.Add($"award:{orderId}"); return Task.CompletedTask; }
        public Task ApplyRefundAsync(int refundId, CancellationToken cancellationToken = default) { Calls.Add($"refund:{refundId}"); return Task.CompletedTask; }
        public Task EvaluateAsync(int userId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<int> ProcessDueAsync(int batchSize = 200, CancellationToken cancellationToken = default) => Task.FromResult(0);
        public Task<LoyaltyStatusDto> GetStatusAsync(int userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LoyaltyCounterSummary> GetCounterSummaryAsync(int userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LoyaltyStatusDto> AdjustAsync(int userId, LoyaltyAdjustmentRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LoyaltyRedeemOptions> GetRedeemOptionsAsync(int userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task RedeemForOrderAsync(int userId, int orderId, int points, decimal discountAmount, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task ReturnRedeemedAsync(int orderId, CancellationToken cancellationToken = default) { Calls.Add($"return:{orderId}"); return Task.CompletedTask; }
        public Task<int> ReturnRedeemedPartAsync(int orderId, int points, string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Loyalty_handlers_react_only_to_completed_orders_and_completed_refunds()
    {
        var loyalty = new RecordingLoyalty();
        var orders = new LoyaltyOrderCompletedHandler(loyalty);
        var refunds = new LoyaltyRefundCompletedHandler(loyalty);

        await orders.HandleAsync(new OrderStatusChanged(7, 3, OrderFulfillmentStatus.Delivered, OrderFulfillmentStatus.CustomerReceived), default);
        await orders.HandleAsync(new OrderStatusChanged(7, 3, OrderFulfillmentStatus.CustomerReceived, OrderFulfillmentStatus.Completed), default);
        await refunds.HandleAsync(new RefundStatusChanged(5, 7, PaymentRefundStatus.Pending, PaymentRefundStatus.Approved, 1000m, "VND"), default);
        await refunds.HandleAsync(new RefundStatusChanged(5, 7, PaymentRefundStatus.ProviderAccepted, PaymentRefundStatus.Completed, 1000m, "VND"), default);

        Assert.Equal(["award:7", "refund:5"], loyalty.Calls);
    }
}
