public interface IOrderService
{
    Task<List<OrderResponseDto>> GetOrdersAsync();
    Task<List<OrderResponseDto>> GetMyOrdersAsync();
    Task AddOrderAsync(CreateOrderDto dto);
    Task UpdateOrderByIdAsync(int orderId, UpdateOrderDto dto);
    Task DeleteOrderByIdAsync(int orderId);
    Task ConfirmOrderAsync(int orderId);
    Task ProcessingOrderAsync(int orderId);
    Task ShippingOrderAsync(int orderId);
    Task DeliverOrderAsync(int orderId);
    Task CancelOrderAsync(int orderId);
    Task ReturnOrderAsync(int orderId);
    Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(int userId);

    Task DeleteOrderItemByOrderItemIdAsync(int orderId, int orderItemId);
    Task UpdateOrderItemQuantityByOrderItemIdAsync(int orderId, int orderItemId, int quantity);
}