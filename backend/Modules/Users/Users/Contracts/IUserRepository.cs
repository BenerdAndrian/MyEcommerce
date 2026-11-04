using es;

public interface IUserRepository : IBaseRepository<User>
{
    Task<int> GetUserRankAsync(int userId);
    // Id hạng → RequiredPoints (bảng nhỏ, đọc 1 lần mỗi lần tính khuyến mãi)
    Task<Dictionary<int, int>> GetRankPointsAsync();


    Task<PagedResult<UserResponseDto>> QueryUsersAsync(UserQueryDto request);
    // null = không có user
    Task<UserResponseDto?> GetUserResponseAsync(int id);

}