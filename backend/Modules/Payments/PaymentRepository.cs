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

    public async Task<List<Payment>> GetAllWithMethodAsync()
    {
        return await _dbSet.AsNoTracking()
            .Include(x => x.PaymentMethods)
            .OrderByDescending(x => x.Id)
            .ToListAsync();
    }

    // Chỉ đọc, kèm phương thức thanh toán (màn chi tiết đơn)
    public async Task<Payment?> GetOrderPaymentWithMethodAsync(int orderId)
    {
        return await _dbSet.AsNoTracking()
            .Include(x => x.PaymentMethods)
            .FirstOrDefaultAsync(x => x.OrderId == orderId && x.AfterSaleId == null);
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

    public async Task<List<int>> GetAfterSalePaymentIdsDueForReconcileAsync(DateTime now, DateTime linkCreatedBefore, int take)
    {
        var transactions = _storeDbContext.Set<PaymentTransaction>();

        return await _dbSet
            .AsNoTracking()
            .Where(x =>
                x.AfterSaleId != null &&
                x.PaymentStatus == PaymentStatus.Pending &&
                (x.NextReconcileAt == null || x.NextReconcileAt <= now) &&
                transactions.Any(t =>
                    t.PaymentId == x.Id &&
                    t.PaymentStatus == PaymentStatus.Pending &&
                    t.CreatedAt <= linkCreatedBefore))
            .OrderBy(x => x.NextReconcileAt != null)
            .ThenBy(x => x.NextReconcileAt)
            .ThenBy(x => x.Id)
            .Select(x => x.Id)
            .Take(take)
            .ToListAsync();
    }

    public async Task<List<Payment>> GetUnresolvedAfterSalePaymentsAsync(bool reviewOnly, CancellationToken cancellationToken = default)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x =>
                x.AfterSaleId != null &&
                x.PaymentStatus == PaymentStatus.Pending &&
                x.ReconcileAttempts > 0 &&
                (!reviewOnly || x.ReconcileReviewRequiredAt != null))
            .OrderByDescending(x => x.ReconcileReviewRequiredAt != null)
            .ThenBy(x => x.Id)
            .Take(500)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<Payment>> GetAfterSalePaymentsAsync(int afterSaleId)
    {
        return await _dbSet.AsNoTracking().Where(x => x.AfterSaleId == afterSaleId).OrderBy(x => x.Id).ToListAsync();
    }



   
}