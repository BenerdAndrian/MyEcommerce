using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

public class WarehouseStaffDto
{
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public int WarehouseId { get; set; }
    public DateTime CreatedAt { get; set; }
}

// Kho người đang đăng nhập được xem (bộ lọc kho ở màn đóng gói / đổi trả / tồn kho của nhân viên)
public class MyWarehouseDto
{
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public interface IWarehouseStaffService
{
    Task<List<WarehouseStaffDto>> GetAsync(int? warehouseId, int? userId);
    // Admin: mọi kho; nhân viên kho: kho được phân công (cùng phạm vi IWarehouseScope.ViewableWarehouseIdsAsync)
    Task<List<MyWarehouseDto>> GetMineAsync(CancellationToken cancellationToken = default);
    // Idempotent. User phải mang role Warehouse (thêm qua PUT api/admin/users/{id}/roles/Warehouse).
    Task<WarehouseStaffDto> AssignAsync(int userId, int warehouseId);
    Task UnassignAsync(int userId, int warehouseId);
}

public class WarehouseStaffService : IWarehouseStaffService
{
    private readonly IBaseRepository<UserWarehouse> _assignments;
    private readonly IUserRepository _userRepository;
    private readonly IUserRoleService _userRoleService;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IWarehouseScope _warehouseScope;

    public WarehouseStaffService(
        IBaseRepository<UserWarehouse> assignments,
        IUserRepository userRepository,
        IUserRoleService userRoleService,
        IWarehouseRepository warehouseRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        IWarehouseScope warehouseScope)
    {
        _warehouseScope = warehouseScope;
        _assignments = assignments;
        _userRepository = userRepository;
        _userRoleService = userRoleService;
        _warehouseRepository = warehouseRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
    }

    public async Task<List<WarehouseStaffDto>> GetAsync(int? warehouseId, int? userId)
    {
        var rows = await _assignments.GetAllAsync(q => q
            .Where(x => (warehouseId == null || x.WarehouseId == warehouseId) && (userId == null || x.UserId == userId))
            .OrderBy(x => x.WarehouseId)
            .ThenBy(x => x.UserId));

        var users = new Dictionary<int, string>();
        foreach (var id in rows.Select(x => x.UserId).Distinct())
            users[id] = (await _userRepository.GetByIdAsync(id))?.UserName ?? string.Empty;

        return rows.Select(x => ToDto(x, users[x.UserId])).ToList();
    }

    public async Task<List<MyWarehouseDto>> GetMineAsync(CancellationToken cancellationToken = default)
    {
        var viewable = await _warehouseScope.ViewableWarehouseIdsAsync(cancellationToken);
        var ids = viewable?.ToList();
        var rows = await _warehouseRepository.GetAllAsync(q => q
            .Where(x => ids == null || ids.Contains(x.Id))
            .OrderBy(x => x.WarehouseName));
        return rows.Select(x => new MyWarehouseDto { WarehouseId = x.Id, WarehouseName = x.WarehouseName, IsActive = x.IsActive }).ToList();
    }

    public async Task<WarehouseStaffDto> AssignAsync(int userId, int warehouseId)
    {
        var user = await _userRepository.GetByIdAsync(userId)
            ?? throw new NotFoundException("Không tìm thấy user.");

        // Có role Warehouse (vai trò chính hoặc bổ sung, vd. Admin + Warehouse) mới được phân công
        if (!(await _userRoleService.GetRoleNamesAsync(userId)).Contains(WarehouseScope.WarehouseRole))
            throw new BadRequestException("Chỉ phân công kho cho tài khoản có vai trò Warehouse.");

        if ((await _warehouseRepository.GetByWarehouseIds([warehouseId])).Count == 0)
            throw new NotFoundException("Không tìm thấy kho.");

        var existing = (await _assignments.GetAllAsync(q => q.Where(x => x.UserId == userId && x.WarehouseId == warehouseId)))
            .FirstOrDefault();
        if (existing != null)
            return ToDto(existing, user.UserName);

        var assignment = new UserWarehouse
        {
            UserId = userId,
            WarehouseId = warehouseId,
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = _currentUserService.UserId
        };

        await _assignments.AddAsync(assignment);
        await _unitOfWork.SaveChangesAsync();

        return ToDto(assignment, user.UserName);
    }

    public async Task UnassignAsync(int userId, int warehouseId)
    {
        var existing = (await _assignments.GetAllAsync(q => q.Where(x => x.UserId == userId && x.WarehouseId == warehouseId)))
            .FirstOrDefault()
            ?? throw new NotFoundException("User chưa được phân công kho này.");

        // GetAllAsync không tracking: xóa theo id
        await _assignments.DeleteByIdAsync(existing.Id);
        await _unitOfWork.SaveChangesAsync();
    }

    private static WarehouseStaffDto ToDto(UserWarehouse x, string userName) => new()
    {
        UserId = x.UserId,
        UserName = userName,
        WarehouseId = x.WarehouseId,
        CreatedAt = x.CreatedAt
    };
}

// Admin phân công nhân viên kho. Nhân viên chỉ thao tác packing/after-sale của kho được phân công.
[ApiController]
[Route("api/admin/warehouse-staff")]
[Authorize(Roles = "Admin")]
public class WarehouseStaffController : ControllerBase
{
    private readonly IWarehouseStaffService _service;

    public WarehouseStaffController(IWarehouseStaffService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType<List<WarehouseStaffDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromQuery] int? warehouseId, [FromQuery] int? userId) =>
        Ok(await _service.GetAsync(warehouseId, userId));

    [HttpPut("users/{userId:int}/warehouses/{warehouseId:int}")]
    [ProducesResponseType<WarehouseStaffDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Assign(int userId, int warehouseId) =>
        Ok(await _service.AssignAsync(userId, warehouseId));

    [HttpDelete("users/{userId:int}/warehouses/{warehouseId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unassign(int userId, int warehouseId)
    {
        await _service.UnassignAsync(userId, warehouseId);
        return NoContent();
    }
}

// GET api/warehouse/my-warehouses: danh sách kho cho bộ lọc của nhân viên kho (api/Warehouse chỉ Admin đọc được)
[ApiController]
[Route("api/warehouse/my-warehouses")]
[Authorize(Roles = "Admin,Warehouse")]
public class MyWarehousesController(IWarehouseStaffService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<List<MyWarehouseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) => Ok(await service.GetMineAsync(cancellationToken));
}
