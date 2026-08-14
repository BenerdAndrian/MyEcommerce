using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class PaymentMethodRepository
    : BaseRepository<PaymentMethods>, IPaymentMethodRepository
{
    public PaymentMethodRepository(StoreDbContext context)
        : base(context)
    {}
        
      
    
}