using es;

public interface ICancelRequestRepository : IBaseRepository<CancellationRequest>
{
    Task<List<CancellationRequest>> GetByUserIdAsync(int userId);
    // Mỗi order chỉ có tối đa 1 cancel request
    Task<CancellationRequest?> GetByOrderIdAsync(int orderId);
}