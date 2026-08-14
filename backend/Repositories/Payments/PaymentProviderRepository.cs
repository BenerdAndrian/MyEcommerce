using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class PaymentProviderRepository
    : BaseRepository<PaymentProvider>, IPaymentProviderRepository
{
    public PaymentProviderRepository(StoreDbContext context)
        : base(context)
    {}
        
      
    
}