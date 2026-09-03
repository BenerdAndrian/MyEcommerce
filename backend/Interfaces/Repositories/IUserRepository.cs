using es;

public interface IUserRepository : IBaseRepository<User>
{
    Task<int> GetUserRankAsync(int userId);
    Task<User?> GetByUsernameAsync(string username);

    Task<User?> GetByEmailAsync(string email);

    Task<bool> ExistsByEmailAsync(
        string email,
        int? excludeUserId = null);
}