using es;

public interface IAuthRepository
{
    public Task<User?> GetUserByUsernameAsync(string username);
    public Task<User?> GetUserByEmailAsync(string email);
}