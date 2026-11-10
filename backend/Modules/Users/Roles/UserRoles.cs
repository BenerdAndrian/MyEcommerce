using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Một tài khoản có thể mang nhiều role (vd. Admin + Warehouse). UserRoles là danh sách đầy đủ, backfill từ
// User.RoleID khi migrate. User.RoleID giữ làm "vai trò chính" (tương thích DTO/API cũ, đăng ký, đổi vai trò
// chính qua PUT api/User/{id}); role hiệu lực = UserRoles ∪ {RoleID} để tài khoản tạo qua đường cũ không mất quyền.
public class UserRole : Entity
{
    public int UserId { get; set; }
    public int RoleId { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? CreatedByUserId { get; set; }
}

public class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("UserRoles");

        builder.HasIndex(x => new { x.UserId, x.RoleId }).IsUnique();
        builder.HasIndex(x => x.RoleId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(x => x.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class UserRolesDto
{
    public int UserId { get; set; }
    public string PrimaryRole { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = [];
}

public interface IUserRoleService
{
    // Role hiệu lực (claims JWT, kiểm quyền nghiệp vụ)
    Task<List<string>> GetRoleNamesAsync(int userId);

    Task<UserRolesDto> GetAsync(int userId);

    // Idempotent
    Task<UserRolesDto> AddAsync(int userId, string roleName);

    // Không gỡ được vai trò chính (đổi vai trò chính trước)
    Task<UserRolesDto> RemoveAsync(int userId, string roleName);

    // Đảm bảo vai trò chính có dòng UserRoles (đăng ký, tạo user, đổi vai trò chính). Caller SaveChanges.
    Task EnsurePrimaryRoleRowAsync(User user);

    // Đổi vai trò chính: role cũ bị THAY (gỡ dòng UserRoles của role cũ), không cộng dồn — nếu không, nhân viên
    // được chuyển từ Customer sang Warehouse vẫn giữ quyền Customer. Muốn giữ cả hai: thêm lại role bổ sung.
    // Caller đặt user.RoleID mới và SaveChanges.
    Task ReplacePrimaryRoleAsync(User user, int previousRoleId);
}

public class UserRoleService : IUserRoleService
{
    private readonly IBaseRepository<UserRole> _userRoles;
    private readonly IBaseRepository<Role> _roles;
    private readonly IUserRepository _users;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;

    public UserRoleService(
        IBaseRepository<UserRole> userRoles,
        IBaseRepository<Role> roles,
        IUserRepository users,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork)
    {
        _userRoles = userRoles;
        _roles = roles;
        _users = users;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
    }

    public async Task<List<string>> GetRoleNamesAsync(int userId)
    {
        var user = await _users.GetByIdAsync(userId)
            ?? throw new NotFoundException("Không tìm thấy user.");

        return await RoleNamesAsync(user);
    }

    public async Task<UserRolesDto> GetAsync(int userId)
    {
        var user = await _users.GetByIdAsync(userId)
            ?? throw new NotFoundException("Không tìm thấy user.");

        return await ToDtoAsync(user);
    }

    public async Task<UserRolesDto> AddAsync(int userId, string roleName)
    {
        var user = await _users.GetByIdAsync(userId)
            ?? throw new NotFoundException("Không tìm thấy user.");
        var role = await FindRoleAsync(roleName);

        if (!await HasRowAsync(userId, role.Id) && role.Id != user.RoleID)
        {
            PrivilegedRoles.EnsureCanHold(user, role.RoleName);
            await _userRoles.AddAsync(new UserRole
            {
                UserId = userId,
                RoleId = role.Id,
                CreatedAt = DateTime.UtcNow,
                CreatedByUserId = _currentUserService.UserId
            });
            await _unitOfWork.SaveChangesAsync();
        }

        return await ToDtoAsync(user);
    }

    public async Task<UserRolesDto> RemoveAsync(int userId, string roleName)
    {
        var user = await _users.GetByIdAsync(userId)
            ?? throw new NotFoundException("Không tìm thấy user.");
        var role = await FindRoleAsync(roleName);

        if (role.Id == user.RoleID)
            throw new BadRequestException("Không gỡ được vai trò chính; đổi vai trò chính (PUT api/User/{id}) trước.");

        var rows = await _userRoles.GetAllAsync(q => q.Where(x => x.UserId == userId && x.RoleId == role.Id));
        if (rows.Count == 0)
            throw new NotFoundException("User không có vai trò này.");

        // GetAllAsync không tracking: xóa theo id (FindAsync dùng lại entity đang được track nếu có)
        foreach (var row in rows)
            await _userRoles.DeleteByIdAsync(row.Id);

        await _unitOfWork.SaveChangesAsync();
        return await ToDtoAsync(user);
    }

    public async Task ReplacePrimaryRoleAsync(User user, int previousRoleId)
    {
        if (previousRoleId != user.RoleID)
        {
            var newRole = await _roles.GetByIdAsync(user.RoleID)
                ?? throw new NotFoundException("Không có vai trò này.");
            PrivilegedRoles.EnsureCanHold(user, newRole.RoleName);

            var old = await _userRoles.GetAllAsync(q => q.Where(x => x.UserId == user.Id && x.RoleId == previousRoleId));
            foreach (var row in old)
                await _userRoles.DeleteByIdAsync(row.Id);
        }

        await EnsurePrimaryRoleRowAsync(user);
    }

    // user phải đã được lưu (có Id). Thiếu dòng này cũng không mất quyền (role hiệu lực luôn gồm RoleID).
    public async Task EnsurePrimaryRoleRowAsync(User user)
    {
        if (user.Id == 0 || await HasRowAsync(user.Id, user.RoleID))
            return;

        await _userRoles.AddAsync(new UserRole
        {
            UserId = user.Id,
            RoleId = user.RoleID,
            CreatedAt = DateTime.UtcNow
        });
    }

    private async Task<bool> HasRowAsync(int userId, int roleId) =>
        (await _userRoles.GetAllAsync(q => q.Where(x => x.UserId == userId && x.RoleId == roleId))).Count > 0;

    private async Task<Role> FindRoleAsync(string roleName) =>
        (await _roles.GetAllAsync(q => q.Where(x => x.RoleName == roleName))).FirstOrDefault()
        ?? throw new NotFoundException($"Không có vai trò {roleName}.");

    private async Task<List<string>> RoleNamesAsync(User user)
    {
        var roleIds = (await _userRoles.GetAllAsync(q => q.Where(x => x.UserId == user.Id)))
            .Select(x => x.RoleId)
            .Append(user.RoleID)
            .Distinct()
            .ToList();

        return (await _roles.GetAllAsync(q => q.Where(x => roleIds.Contains(x.Id))))
            .OrderBy(x => x.Id == user.RoleID ? 0 : 1)
            .ThenBy(x => x.Id)
            .Select(x => x.RoleName)
            .ToList();
    }

    private async Task<UserRolesDto> ToDtoAsync(User user)
    {
        var names = await RoleNamesAsync(user);

        return new UserRolesDto
        {
            UserId = user.Id,
            PrimaryRole = names.FirstOrDefault() ?? string.Empty,
            Roles = names
        };
    }
}

// Admin gán/gỡ vai trò bổ sung (vd. thêm Warehouse cho Admin). Role trong JWT có hiệu lực từ lần đăng nhập sau
// (token hết hạn sau 1 giờ); phân công kho (api/admin/warehouse-staff) đọc DB nên có hiệu lực ngay.
[ApiController]
[Route("api/admin/users/{userId:int}/roles")]
[Authorize(Roles = "Admin")]
public class UserRolesController : ControllerBase
{
    private readonly IUserRoleService _service;

    public UserRolesController(IUserRoleService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType<UserRolesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int userId) => Ok(await _service.GetAsync(userId));

    [HttpPut("{roleName}")]
    [ProducesResponseType<UserRolesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Add(int userId, string roleName) => Ok(await _service.AddAsync(userId, roleName));

    [HttpDelete("{roleName}")]
    [ProducesResponseType<UserRolesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Remove(int userId, string roleName) => Ok(await _service.RemoveAsync(userId, roleName));
}

// Quy tắc C (user duyệt s15): role vận hành (Admin, Warehouse; + Cashier / StoreManager vì giữ tiền, POS 2026-10-27) chỉ gán cho tài khoản đã xác thực email —
// tài khoản này nhận thông báo vận hành / khôi phục mật khẩu qua email, email sai = mất kiểm soát tài khoản quyền cao.
// Áp khi gán role bổ sung (UserRoleService.AddAsync) và khi đổi role chính (UserService.UpdateUserById).
public static class PrivilegedRoles
{
    public static readonly IReadOnlySet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Admin", "Warehouse", StaffRoleNames.Cashier, StaffRoleNames.StoreManager, InvoiceSeriesRules.AccountantRole, StaffRoleNames.Kitchen, StaffRoleNames.Waiter };

    public static void EnsureCanHold(User user, string roleName)
    {
        if (Names.Contains(roleName) && user.EmailConfirmedAt == null)
            throw new BadRequestException($"Tài khoản cần xác thực email trước khi được gán vai trò {roleName}.");
    }
}

// Tên role của nhân viên cửa hàng: nằm ở lõi (chỉ là chuỗi) để lõi kiểm quyền được mà không cần module Stores.
public static class StaffRoleNames
{
    public const string Cashier = "Cashier";
    public const string StoreManager = "StoreManager";
    public const string Kitchen = "Kitchen";
    public const string Waiter = "Waiter";
}
