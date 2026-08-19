using es;

public interface IOrderService
{
    Task<List<OrderResponseDto>> GetOrdersAsync();
    Task<List<OrderResponseDto>> GetMyOrdersAsync();
    Task AddOrderAsync(CreateOrderDto dto);
    Task UpdateOrderByIdAsync(int orderId, UpdateOrderDto dto);
    Task ConfirmOrderAsync(int orderId);
    Task ProcessingOrderAsync(int orderId);
    Task ShippingOrderAsync(int orderId);
    Task DeliverOrderAsync(int orderId);
    Task CancelOrderRequestAsync(int orderId, CancelOrderRequestDto dto);
    // Task ReturnOrderAsync(int orderId);
    Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(int userId);
    Task DeleteOrderByIdAsync(int orderId);
    Task DeleteOrderItemByOrderItemIdAsync(int orderId, int orderItemId);
    Task UpdateOrderItemQuantityByOrderItemIdAsync(int orderId, int orderItemId, int quantity);
}