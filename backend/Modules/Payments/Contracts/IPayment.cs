using es;

public interface IPaymentService
{
    Task<Payment> CreateAsync(CreatePaymentRequest payment);
    Task<List<PaymentResultDto>> GetPaymentsAsync();

    Task SwitchPaymentMethodStatusActive(int paymentMethodId);
    Task SwitchPaymentMethodStatusDeActive(int paymentMethodId);
    Task<List<PaymentTransactionResultDto>> GetAllPaymentTransactionByPaymentId(int paymentId);
    // Task HandleCallbackAsync(request);
    
    
    // Task<PaymentCreationResult> InitiatePaymentAsync(int paymentId);
    Task ExecutePayment();
    Task Refund(int userId);
     Task<PaymentMethods> ValidatePaymentMethodAsync(
        int paymentMethodId);

}