using es;

public class RoleService : IRoleService
{
    private readonly IRoleRepository _roleRepository;

    public RoleService(IRoleRepository roleRepository)
    {
        _roleRepository = roleRepository;
    }

    public async Task<List<RoleResponseDto>> GetRoles()
    {
        var roles = await _roleRepository.GetAllAsync();

        return roles.Select(r => new RoleResponseDto
        {
            RoleID = r.RoleID,
            RoleName = r.RoleName
        }).ToList();
    }

    public async Task<RoleResponseDto> GetRoleById(int id)
    {
        var role = await _roleRepository.GetByIDAsync(id);

        if (role == null)
            throw new NotFoundException("Không tìm thấy role.");

        return new RoleResponseDto
        {
            RoleID = role.RoleID,
            RoleName = role.RoleName
        };
    }
}