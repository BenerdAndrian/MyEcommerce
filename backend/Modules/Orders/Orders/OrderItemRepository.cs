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
        var orderItem = await _dbSet.FirstOrDefaultAsync(x=>x.Id == orderItemId);
        orderItem?.Quantity = quantity;
    }

    public async Task<OrderItem?> GetByOrderIdAndProductVariantIdAsync(int OrderId, int ProductVariantId,CancellationToken token)
    {
        return await _dbSet.FirstOrDefaultAsync(x=>x.OrderID == OrderId && x.ProductVariantID == ProductVariantId);
    }
}