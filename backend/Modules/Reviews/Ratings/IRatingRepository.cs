using es;

public interface IRatingRepository : IBaseRepository<Rating>
{
    Task<List<Rating>?> getByUserIdAsync(int userId);
    Task<List<Rating>>GetByProductIdAsync(int productId);
    Task<Rating>GetRatingById(int id);
    Task<List<Rating>>GetAllRatingsAsync();
}