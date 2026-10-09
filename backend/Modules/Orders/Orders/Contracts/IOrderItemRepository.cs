using es;

public interface IOrderItemRepository : IBaseRepository<OrderItem>
{
    Task<List<OrderItem>> GetOrderItemsByOrderIdAsync(int orderId);
    Task<OrderItem> GetByOrderIdAndProductVariantIdAsync(int OrderId, int ProductVariantId,CancellationToken token);

    Task UpdateOrderItemQuantityByOrderItemIdAsync(int orderItemId, int quantity);

}