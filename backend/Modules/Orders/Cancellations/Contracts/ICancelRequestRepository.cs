using es;

public interface ICancelRequestRepository : IBaseRepository<CancellationRequest>
{
    Task<List<CancellationRequest>> GetByUserIdAsync(int userId);
}