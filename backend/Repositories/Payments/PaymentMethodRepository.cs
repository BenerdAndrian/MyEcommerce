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
        var paymentMethod = await _dbSet.FirstOrDefaultAsync(x => x.PaymentMethodId == paymentMethodId);
        paymentMethod?.isActive = true;
    }

    public async Task DeActivatePaymentMethodByPaymentMethodId(int paymentMethodId)
    {
        var paymentMethod = await _dbSet.FirstOrDefaultAsync(x => x.PaymentMethodId == paymentMethodId);
        paymentMethod?.isActive = false;
    }
}