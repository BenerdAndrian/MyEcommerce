using es;

public interface IAuthRepository : IBaseRepository<User>
{
    public Task<User?> GetUserByUsernameAsync(string username);
    public Task<User?> GetUserByEmailAsync(string email);
}