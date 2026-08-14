using es;

public interface IPaymentService
{
    Task<Payment> CreateAsync(CreatePaymentRequest payment);
    Task<PaymentCreationResult> InitiatePaymentAsync(int paymentId);
    Task ExecutePayment();
    Task Refund(int userId);
}