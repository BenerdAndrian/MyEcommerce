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

public interface IWarehouseStaffService
{
    Task<List<WarehouseStaffDto>> GetAsync(int? warehouseId, int? userId);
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

    public WarehouseStaffService(
        IBaseRepository<UserWarehouse> assignments,
        IUserRepository userRepository,
        IUserRoleService userRoleService,
        IWarehouseRepository warehouseRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork)
    {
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
    public async Task<IActionResult> Get([FromQuery] int? warehouseId, [FromQuery] int? userId) =>
        Ok(await _service.GetAsync(warehouseId, userId));

    [HttpPut("users/{userId:int}/warehouses/{warehouseId:int}")]
    public async Task<IActionResult> Assign(int userId, int warehouseId) =>
        Ok(await _service.AssignAsync(userId, warehouseId));

    [HttpDelete("users/{userId:int}/warehouses/{warehouseId:int}")]
    public async Task<IActionResult> Unassign(int userId, int warehouseId)
    {
        await _service.UnassignAsync(userId, warehouseId);
        return NoContent();
    }
}
