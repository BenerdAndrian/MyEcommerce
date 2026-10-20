using backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Security;

// Tìm thấy bằng live E2E (s12): đăng ký tạo dòng UserRoles(Customer); admin đổi vai trò chính sang Warehouse
// nhưng dòng Customer còn lại → nhân viên kho vẫn mang quyền Customer. Đổi vai trò chính phải THAY role cũ.
public class UserRoleTests
{
    [Fact]
    public async Task Changing_the_primary_role_replaces_the_old_one_and_keeps_extra_roles()
    {
        await using var app = new AppHarness();
        var registered = await app.RunAsync(sp => sp.GetRequiredService<IAuthService>().RegisterAsync(new RegisterRequestDto
        {
            Username = "staff01",
            Email = "staff01@shop.invalid",
            Password = "Dev-Only-Pass1!"
        }));

        Task<List<string>> Roles() => app.RunAsync(sp => sp.GetRequiredService<IUserRoleService>().GetRoleNamesAsync(registered.Id));
        Assert.Equal(["Customer"], await Roles());

        app.ActAs(1, "Admin");
        Task SetPrimary(int roleId) => app.RunAsync(sp => sp.GetRequiredService<IUserService>().UpdateUserById(registered.Id, new UpdateUserDto
        {
            UserName = "staff01",
            Email = "staff01@shop.invalid",
            RoleID = roleId
        }));

        // Quy tắc C (s15): chưa xác thực email → không được nhận role vận hành (role chính hay bổ sung)
        await Assert.ThrowsAsync<BadRequestException>(() => SetPrimary(4));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IUserRoleService>().AddAsync(registered.Id, "Admin")));
        Assert.Equal(["Customer"], await Roles());
        await app.RunAsync(sp => sp.GetRequiredService<IAccountService>().VerifyEmailAsync(app.Emails.LastToken("staff01@shop.invalid")));

        // Customer → Warehouse: không còn Customer
        await SetPrimary(4);
        Assert.Equal(["Warehouse"], await Roles());

        // Thêm Admin làm vai trò bổ sung rồi đổi vai trò chính Warehouse → Admin: Warehouse bị thay, Admin giữ
        await app.RunAsync(sp => sp.GetRequiredService<IUserRoleService>().AddAsync(registered.Id, "Customer"));
        Assert.Equal(["Warehouse", "Customer"], await Roles());
        await SetPrimary(1);
        Assert.Equal(["Admin", "Customer"], await Roles());
    }
}
