using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class PaymentTransactionRepository : BaseRepository<PaymentTransaction>, IPaymentTransactionRepository
{
    public PaymentTransactionRepository(StoreDbContext context):base(context){}
    public async Task<List<PaymentTransaction>> GetAllPaymentTransactionByPaymentIdAsync(int paymentId)
    {
        return await _dbSet.Where(x=>x.PaymentId == paymentId).ToListAsync();
    }

    // Chỉ đọc, kèm Payment + phương thức (màn admin: orderId, tên phương thức)
    public async Task<List<PaymentTransaction>> GetByPaymentIdWithDetailsAsync(int paymentId)
    {
        return await _dbSet.AsNoTracking()
            .Include(x => x.Payment).ThenInclude(x => x.PaymentMethods)
            .Where(x => x.PaymentId == paymentId)
            .OrderBy(x => x.Id)
            .ToListAsync();
    }
}
