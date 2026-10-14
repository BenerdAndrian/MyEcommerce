using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class PaymentMethodRepository
    : BaseRepository<PaymentMethods>, IPaymentMethodRepository
{
    public PaymentMethodRepository(StoreDbContext context)
        : base(context)
    { }


    public async Task ActivatePaymentMethodByPaymentMethodId(int paymentMethodId)
    {
        var paymentMethod = await _dbSet.FirstOrDefaultAsync(x => x.Id == paymentMethodId);
        paymentMethod?.isActive = true;
    }

    public async Task DeActivatePaymentMethodByPaymentMethodId(int paymentMethodId)
    {
        var paymentMethod = await _dbSet.FirstOrDefaultAsync(x => x.Id == paymentMethodId);
        paymentMethod?.isActive = false;
    }

    public async Task<PaymentMethods?> GetForCheckoutReconcileAsync(int paymentMethodId)
    {
        return await _dbSet
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == paymentMethodId);
    }
}
