// Cổng thanh toán online cắm vào hệ thống qua IPaymentProvider (khóa = PaymentMethods.PaymentCode).
// Provider chỉ lo giao thức của cổng (ký link, xác thực callback, diễn giải mã truy vấn/hoàn tiền);
// nghiệp vụ (ghi nhận idempotent, nghĩa vụ hoàn tiền, đối soát, after-sale) nằm ở OnlinePaymentService /
// PaymentRefundService và dùng chung cho mọi provider.
// Thêm provider mới: 1 lớp IPaymentProvider + đăng ký DI + endpoint callback (định dạng phản hồi của cổng)
// gọi IOnlinePaymentService.HandleCallbackAsync + 1 dòng PaymentMethods (Online) cùng PaymentCode.
public interface IPaymentProvider
{
    // Trùng PaymentMethods.PaymentCode (vd. "VNPAY")
    string Code { get; }

    // Đủ cấu hình (merchant code/secret...) để gọi cổng
    bool IsConfigured { get; }

    // Thời gian sống của link thanh toán (phút)
    int LinkLifetimeMinutes { get; }

    // null = hợp lệ; khác null = lý do cổng không nhận số tiền này (vd. VND không nguyên)
    string? ValidateAmount(decimal amount, string currency);

    // Link chuyển hướng khách sang cổng cho 1 giao dịch (PaymentTransaction.Id là mã tham chiếu gửi cổng)
    string BuildPaymentLink(PaymentLinkRequest request);

    // Xác thực + đọc callback (IPN server-to-server hoặc redirect trình duyệt)
    ProviderCallback ParseCallback(IReadOnlyList<KeyValuePair<string, string>> parameters);

    // Hỏi trạng thái 1 giao dịch thanh toán tại cổng (chỉ đọc). linkExpiresAt: sau mốc này giao dịch
    // "chưa hoàn tất" được coi là bỏ dở.
    Task<ProviderPaymentStatus> QueryPaymentAsync(
        PaymentTransaction transaction,
        DateTime linkExpiresAt,
        DateTime utcNow,
        CancellationToken cancellationToken);

    // Gửi yêu cầu hoàn tiền cho giao dịch thanh toán gốc. Không được tự gửi lại khi kết quả chưa rõ.
    Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken cancellationToken);

    // Hỏi trạng thái hoàn tiền của giao dịch gốc (chỉ đọc)
    Task<ProviderRefundResult> QueryRefundAsync(ProviderRefundRequest request, CancellationToken cancellationToken);
}

public sealed record PaymentLinkRequest(
    PaymentTransaction Transaction,
    decimal Amount,
    string Currency,
    string Description,
    string ClientIp,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc);

public sealed class ProviderCallback
{
    // false = sai chữ ký / thiếu cấu hình: không được dùng các field còn lại
    public bool IsAuthentic { get; init; }

    // PaymentTransaction.Id do mình gửi cổng (null = không đọc được)
    public int? TransactionId { get; init; }

    // Số tiền cổng báo (đơn vị tiền chính, vd. VND); null = không đọc được
    public decimal? Amount { get; init; }

    public bool IsSuccess { get; init; }

    public string? ProviderTransactionNo { get; init; }

    public string? ResponseCode { get; init; }
}

public enum ProviderPaymentState
{
    // Cổng xác nhận đã thu tiền (Amount/ProviderTransactionNo có giá trị)
    Paid,
    // Cổng xác nhận chưa thu (không tìm thấy, lỗi, đảo, bỏ dở sau khi link hết hạn)
    NotPaid,
    // Không kết luận được (timeout, HTTP lỗi, sai chữ ký, mã lạ...) → không được coi là thất bại
    Unknown
}

public sealed record ProviderPaymentStatus(
    ProviderPaymentState State,
    string Reason,
    decimal? Amount = null,
    string? ProviderTransactionNo = null);

public sealed class ProviderRefundRequest
{
    // Mã yêu cầu duy nhất do mình sinh (lưu trước khi gọi cổng)
    public required string RequestId { get; init; }
    // Giao dịch thanh toán gốc
    public required PaymentTransaction Transaction { get; init; }
    public required decimal Amount { get; init; }
    public required string Currency { get; init; }
    // true = hoàn toàn bộ số tiền của giao dịch gốc
    public required bool IsFullRefund { get; init; }
    public required string Reason { get; init; }
    public required string CreatedBy { get; init; }
}

public enum ProviderRefundState
{
    // Cổng xác nhận tiền đã hoàn (ProviderReference = mã giao dịch hoàn)
    Completed,
    // Cổng đã nhận, đang xử lý/chuyển ngân hàng: hỏi lại sau
    Accepted,
    // Cổng từ chối rõ ràng: chắc chắn không có tiền đi
    Rejected,
    // Không kết luận được (timeout, HTTP lỗi, sai chữ ký, mã lạ) → giữ nguyên, đối soát, không gửi lại
    Unknown
}

public sealed record ProviderRefundResult(
    ProviderRefundState State,
    string Reason,
    string? ProviderReference = null);

public interface IPaymentProviderRegistry
{
    // null = không có provider online cho mã này (vd. COD)
    IPaymentProvider? Find(string? paymentCode);

    IReadOnlyList<IPaymentProvider> All { get; }
}

public class PaymentProviderRegistry : IPaymentProviderRegistry
{
    private readonly IEnumerable<IPaymentProvider> _providers;

    public PaymentProviderRegistry(IEnumerable<IPaymentProvider> providers)
    {
        _providers = providers;
    }

    public IReadOnlyList<IPaymentProvider> All => _providers.ToList();

    public IPaymentProvider? Find(string? paymentCode) =>
        string.IsNullOrWhiteSpace(paymentCode)
            ? null
            : _providers.FirstOrDefault(x => string.Equals(x.Code, paymentCode, StringComparison.OrdinalIgnoreCase));
}
