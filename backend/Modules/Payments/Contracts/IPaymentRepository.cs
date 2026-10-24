using es;

public interface IPaymentRepository : IBaseRepository<Payment>
{
  Task<Payment?> GetPaymentByOrderId(int orderId);
  // Chỉ đọc, kèm phương thức thanh toán; lọc + phân trang trong SQL (admin, s15t)
  Task<PagedResult<Payment>> QueryAsync(PaymentQueryDto request);
    Task<Payment?> GetOrderPaymentWithMethodAsync(int orderId);
  // Khoản thu thêm của after-sale (tracking) theo mục đích; danh sách (không tracking)
  Task<Payment?> GetAfterSalePaymentAsync(int afterSaleId, PaymentPurpose purpose);
  Task<List<Payment>> GetAfterSalePaymentsAsync(int afterSaleId);
  // Khoản thu after-sale còn Pending có link VNPay đã hết hạn mà giao dịch chưa có kết quả (cần QueryDR)
  Task<List<int>> GetAfterSalePaymentIdsDueForReconcileAsync(DateTime now, DateTime linkCreatedBefore, int take);
  // Khoản thu after-sale đã từng QueryDR chưa xác định (hàng đợi admin)
  Task<List<Payment>> GetUnresolvedAfterSalePaymentsAsync(bool reviewOnly, CancellationToken cancellationToken = default);
  // Payment online còn Pending của đơn chờ xác nhận đã quá hạn thanh toán (kèm Orders), cho admin theo dõi đối soát
  Task<List<Payment>> GetUnresolvedOnlinePaymentsAsync(DateTime now, bool reviewOnly, CancellationToken cancellationToken = default);
}