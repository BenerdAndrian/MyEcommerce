using es;

public interface IPaymentRepository : IBaseRepository<Payment>
{
  Task<Payment?> GetPaymentByOrderId(int orderId);
  Task UpdateOrderPaymentMethod(int paymentId, int paymentMethodId);
}