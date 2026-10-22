public interface IPaymentTransactionRepository : IBaseRepository<PaymentTransaction>
{
    Task<List<PaymentTransaction>> GetAllPaymentTransactionByPaymentIdAsync(int paymentId);
    Task<List<PaymentTransaction>> GetByPaymentIdWithDetailsAsync(int paymentId);
}