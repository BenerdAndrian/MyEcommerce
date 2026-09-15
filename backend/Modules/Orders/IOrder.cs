using es;

public interface IOrderService
{
    Task OrderAsync(List<OrderItem> orderItems);
    Task<List<OrderResponseDto>> GetOrdersAsync();
    Task<List<OrderResponseDto>> GetMyOrdersAsync();
    Task CheckoutMyCartAsync(List<OrderItemDto> productVariants);
    Task CheckoutNowAsync(OrderItemDto dto);
    Task UpdateOrderByIdAsync(int orderId, UpdateOrderDto dto);
    Task ConfirmOrderAsync(int orderId);
    Task ProcessingOrderAsync(int orderId);
    Task ShippingOrderAsync(int orderId);
    Task DeliverOrderAsync(int orderId);
    // Task ReturnOrderAsync(int orderId);
    Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(int userId);
    Task DeleteOrderByIdAsync(int orderId);
    Task DeleteOrderByOrderEntityAsync(Order order);
    Task DeleteOrderItemByOrderItemIdAsync(int orderId, int orderItemId);
    Task UpdateOrderItemQuantityByOrderItemIdAsync(int orderId, int orderItemId, int quantity);
}