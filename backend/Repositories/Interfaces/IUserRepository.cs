using es;

public interface IUserRepository : IBaseRepository<User>
{
    Task<User?> GetByUsernameAsync(string username);

    Task<User?> GetByEmailAsync(string email);

    Task<bool> ExistsByEmailAsync(
        string email,
        int? excludeUserId = null);
}