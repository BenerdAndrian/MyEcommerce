public interface IOrderService
{
    Task<List<OrderResponseDto>> GetOrdersAsync();
    Task<List<OrderResponseDto>> GetMyOrdersAsync();
    Task AddOrderAsync(CreateOrderDto dto);
    Task UpdateOrderByIdAsync(int orderId, UpdateOrderDto dto);
    Task DeleteOrderByIdAsync(int orderId);
    
    Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(int userId);
}