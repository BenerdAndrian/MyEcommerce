public interface IPaymentTransactionRepository : IBaseRepository<PaymentTransaction>
{
    Task<List<PaymentTransaction>> GetAllPaymentTransactionByPaymentIdAsync(int paymentId);
}