using es;

public interface IPaymentMethodRepository : IBaseRepository<PaymentMethods>
{
  Task ActivatePaymentMethodByPaymentMethodId(int paymentMethodId);
 Task DeActivatePaymentMethodByPaymentMethodId(int paymentMethodId);

 Task<PaymentMethods?> GetForCheckoutReconcileAsync(int paymentMethodId);
}