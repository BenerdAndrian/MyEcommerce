using es;

public interface IPaymentService
{
    Task<Payment> CreateAsync(CreatePaymentRequest payment);
    Task<List<PaymentResultDto>> GetPaymentsAsync();

    Task UpdateOrderPaymentMethod(int paymentId, int paymentMethodId);
    Task SwitchPaymentMethodStatusActive(int paymentMethodId);
    Task SwitchPaymentMethodStatusDeActive(int paymentMethodId);
    Task<List<PaymentTransactionResultDto>> GetAllPaymentTransactionByPaymentId(int paymentId);
    // Task HandleCallbackAsync(request);
    
    
    // Task<PaymentCreationResult> InitiatePaymentAsync(int paymentId);
    Task ExecutePayment();
    Task Refund(int userId);
     Task<PaymentMethods> ValidatePaymentMethodAsync(
        int paymentMethodId);

    Task<List<PaymentChange>> CheckoutReconcile(
        PaymentReconcileInput input);
}