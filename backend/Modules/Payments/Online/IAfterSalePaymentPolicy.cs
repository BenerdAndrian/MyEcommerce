// P5 2026-11-02: Payments hỏi module after-sales "khoản thu này còn hiệu lực không" (đúng trạng thái nghiệp vụ, đúng số tiền đã chốt, theo từng loại khoản).
// Dùng khi mở link và khi cổng báo đã thu tiền: hết hiệu lực mà tiền vẫn về → nghĩa vụ hoàn. Không đăng ký (bộ cài không có after-sales) → luôn còn.
public interface IAfterSalePaymentPolicy
{
    // null = còn hiệu lực; khác null = lý do
    Task<string?> WhyNotCollectibleAsync(es.Payment payment, CancellationToken cancellationToken);
}
