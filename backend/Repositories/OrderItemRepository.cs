using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class OrderItemRepository : BaseRepository<OrderItem>,IOrderItemRepository
{
    public OrderItemRepository(StoreDbContext context) : base(context){}
    public async Task<List<OrderItem>> GetOrderItemsByOrderIdAsync(int orderId)
    {
        return await _dbSet.Where(x=>x.OrderID == orderId).ToListAsync();
    }

    public async Task UpdateOrderItemQuantityByOrderItemIdAsync(int orderItemId, int quantity)
    {
        var orderItem = await _dbSet.FirstOrDefaultAsync(x=>x.OrderItemID == orderItemId);
        orderItem?.Quantity = quantity;
    }
}