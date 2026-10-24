using es;

public interface IPaymentService
{
    Task<Payment> CreateAsync(CreatePaymentRequest payment);
    Task<PagedResult<PaymentResultDto>> GetPaymentsAsync(PaymentQueryDto request);
    Task<List<PaymentMethodAdminDto>> GetPaymentMethodsAsync();

    Task SwitchPaymentMethodStatusActive(int paymentMethodId);
    Task SwitchPaymentMethodStatusDeActive(int paymentMethodId);
    Task<List<PaymentTransactionResultDto>> GetAllPaymentTransactionByPaymentId(int paymentId);
     Task<PaymentMethods> ValidatePaymentMethodAsync(
        int paymentMethodId);

}
