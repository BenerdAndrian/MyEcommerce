using es;

public interface IPaymentRepository : IBaseRepository<Payment>
{
  Task<Payment?> GetPaymentByOrderId(int orderId);
  Task UpdateOrderPaymentMethod(int paymentId, int paymentMethodId);
  // Payment online còn Pending của đơn chờ xác nhận đã quá hạn thanh toán (kèm Orders), cho admin theo dõi đối soát
  Task<List<Payment>> GetUnresolvedOnlinePaymentsAsync(DateTime now, bool reviewOnly, CancellationToken cancellationToken = default);
}