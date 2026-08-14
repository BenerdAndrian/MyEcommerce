using es;

public interface IPaymentRepository : IBaseRepository<Payment>
{
  Task<Payment?> GetPaymentByOrderId(int orderId);
}