using es;

public interface IPaymentRepository : IBaseRepository<Payment>
{
  Task<Payment?> GetPaymentByOrderId(int orderId);
  Task UpdateOrderPaymentMethod(int paymentId, int paymentMethodId);
  // Khoản thu thêm của after-sale (tracking) theo mục đích; danh sách (không tracking)
  Task<Payment?> GetAfterSalePaymentAsync(int afterSaleId, PaymentPurpose purpose);
  Task<List<Payment>> GetAfterSalePaymentsAsync(int afterSaleId);
  // Payment online còn Pending của đơn chờ xác nhận đã quá hạn thanh toán (kèm Orders), cho admin theo dõi đối soát
  Task<List<Payment>> GetUnresolvedOnlinePaymentsAsync(DateTime now, bool reviewOnly, CancellationToken cancellationToken = default);
}