// 2026-11-01: điểm mở rộng — trước khi tạo link thanh toán khoản thu after-sale, module after-sales được cập nhật khoản đó
// (vd. báo lại phí gửi hàng đổi đã quá hạn khi khách chưa trả gì). Chỉ gọi sau khi đã kiểm khách là chủ yêu cầu.
public interface IAfterSalePaymentPreparer
{
    Task PrepareAsync(int afterSaleId, CancellationToken cancellationToken);
}
