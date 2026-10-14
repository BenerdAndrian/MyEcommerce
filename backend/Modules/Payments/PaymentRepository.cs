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
        // Payment của đơn (khoản thu after-sale có AfterSaleId, không phải payment của đơn)
        return await _dbSet.FirstOrDefaultAsync(x=>x.OrderId == orderId && x.AfterSaleId == null);
    }

    public async Task<List<Payment>> GetUnresolvedOnlinePaymentsAsync(
        DateTime now,
        bool reviewOnly,
        CancellationToken cancellationToken = default)
    {
        return await _dbSet
            .AsNoTracking()
            .Include(x => x.Orders)
            .Where(x =>
                x.AfterSaleId == null &&
                x.PaymentStatus == PaymentStatus.Pending &&
                x.PaymentMethods.PaymentMethodType == PaymentMethodType.Online &&
                x.Orders.OrderFulfillmentStatus == OrderFulfillmentStatus.PendingConfirmation &&
                (x.ReconcileAttempts > 0 || (x.Orders.PaymentExpiresAt != null && x.Orders.PaymentExpiresAt <= now)) &&
                (!reviewOnly || x.ReconcileReviewRequiredAt != null))
            .OrderByDescending(x => x.ReconcileReviewRequiredAt != null)
            .ThenBy(x => x.OrderId)
            .Take(500)
            .ToListAsync(cancellationToken);
    }

    public async Task<Payment?> GetAfterSalePaymentAsync(int afterSaleId, PaymentPurpose purpose)
    {
        return await _dbSet.FirstOrDefaultAsync(x => x.AfterSaleId == afterSaleId && x.Purpose == purpose);
    }

    public async Task<List<Payment>> GetAfterSalePaymentsAsync(int afterSaleId)
    {
        return await _dbSet.AsNoTracking().Where(x => x.AfterSaleId == afterSaleId).OrderBy(x => x.Id).ToListAsync();
    }

    public async Task UpdateOrderPaymentMethod(int paymentId, int paymentMethodId)
    {
        var payment = await _dbSet.FirstOrDefaultAsync(x=>x.Id == paymentId);
        payment?.PaymentMethodId = paymentMethodId;
    }

   
}