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
        // s15r: dòng khách trả tiền (không lấy nhầm quà / vật tư add-on cùng variant), kèm add-on của dòng
        return await _dbSet
            .Include(x => x.AddOns)
            .FirstOrDefaultAsync(x => x.OrderID == OrderId && x.ProductVariantID == ProductVariantId &&
                                      !x.IsGift && !x.IsAddOnMaterial, token);
    }
}