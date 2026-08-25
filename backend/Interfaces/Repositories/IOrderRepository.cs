using es;

public interface IOrderRepository : IBaseRepository<Order>
{
    Task <List<Order>> GetOrdersByUserIdAsync(int userId);
    Task<List<Order>> GetAllOrdersAsync();
    //
    Task<Order?> GetByIdWithItemsAsync(int orderId);
    Task<bool> HasUserHasPurchasedProduct(int userId, int productId);
    
}