using es;

public interface IUserRepository : IBaseRepository<User>
{
    Task<int> GetUserRankAsync(int userId);
    // Id hạng → RequiredPoints (bảng nhỏ, đọc 1 lần mỗi lần tính khuyến mãi)
    Task<Dictionary<int, int>> GetRankPointsAsync();
    Task<User?> GetByUsernameAsync(string username);

    Task<User?> GetByEmailAsync(string email);

    Task<PagedResult<UserResponseDto>> QueryUsersAsync(UserQueryDto request);

    Task<bool> ExistsByEmailAsync(
        string email,
        int? excludeUserId = null);
}