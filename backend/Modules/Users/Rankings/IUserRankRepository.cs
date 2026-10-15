using es;

public interface IUserRankRepository : IBaseRepository<UserRank>
{
     Task<List<User>> GetUsersByRankIdAsync(int rankId);
     Task<List<UserRank>> GetAllUserRanksAsync();

    Task<UserRank?> GetCurrentUserRankAsync(int userId);

    Task<List<UserRank>> GetUserRankHistoryAsync(int userId);

    Task<UserRank?> GetUserRankByIdAsync(int id);

    Task<bool> HasCurrentRankAsync(int userId);

    Task<bool> HasRankAsync(int userId, int rankId);

    // Có user nào từng/đang giữ rank này (kể cả lịch sử đã hết hạn)
    Task<bool> AnyForRankAsync(int rankId);
}