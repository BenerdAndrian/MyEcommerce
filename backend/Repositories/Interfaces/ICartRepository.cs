using es;

public interface ICartRepository : IBaseRepository<Cart>
{
    Task<Cart?>GetByUserIdAsync(int userId);
}