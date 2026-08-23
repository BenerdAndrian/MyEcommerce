using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class OrderRepository
    : BaseRepository<Order>,
      IOrderRepository
{
    public OrderRepository(StoreDbContext context)
       : base(context)
    {

    }

    public async Task<List<Order>> GetAllOrdersAsync()
    {
        return await _dbSet.Include(x => x.OrderItems)
       .ThenInclude(x => x.ProductVariants)
       .ThenInclude(x => x.ProductVariantValues)
       .ThenInclude(x => x.OptionValue)
       .ThenInclude(x => x.ProductOptions)
       .ToListAsync();
    }

    public async Task<List<Order>> GetOrdersByUserIdAsync(int userId)
    {
        return await
         _dbSet.Include(x => x.OrderItems)
                    .ThenInclude(x => x.ProductVariants)
                    .ThenInclude(x => x.Product)
                    .Include(x => x.OrderItems)
                    .ThenInclude(x => x.ProductVariants)
                    .ThenInclude(x => x.ProductVariantValues)
                    .ThenInclude(x => x.OptionValue)
                    .ThenInclude(x => x.ProductOptions)
                    .Where(x => x.UserID == userId).ToListAsync();
    }

    public async Task<Order?> GetByIdWithItemsAsync(int orderId)
    {
        return await _dbSet
            .Include(x => x.OrderItems)
            .FirstOrDefaultAsync(x => x.OrderID == orderId);
    }

}