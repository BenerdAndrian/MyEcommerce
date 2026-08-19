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
}