public interface IRoleService
{
    Task<List<RoleResponseDto>> GetRoles();
    Task<RoleResponseDto> GetRoleById(int id);
}