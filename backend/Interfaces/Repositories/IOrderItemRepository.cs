using es;

public interface IOrderItemRepository : IBaseRepository<OrderItem>
{
    Task<List<OrderItem>> GetOrderItemsByOrderIdAsync(int orderId);

    Task UpdateOrderItemQuantityByOrderItemIdAsync(int orderItemId, int quantity);

}