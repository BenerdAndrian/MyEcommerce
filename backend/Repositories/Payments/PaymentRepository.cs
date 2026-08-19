using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class PaymentRepository
    : BaseRepository<Payment>, IPaymentRepository
{
    public PaymentRepository(StoreDbContext context)
        : base(context)
    {}
        
    public async Task<Payment?> GetPaymentByOrderId(int orderId)
    {
        return await _dbSet.FirstOrDefaultAsync(x=>x.OrderId == orderId);
    }

    public async Task UpdateOrderPaymentMethod(int paymentId, int paymentMethodId)
    {
        var payment = await _dbSet.FirstOrDefaultAsync(x=>x.PaymentId == paymentId);
        payment?.PaymentMethodId = paymentMethodId;
    }

   
}