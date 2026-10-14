// Phần giao thức HTTP riêng của VNPay quanh nghiệp vụ chung (IOnlinePaymentService): định dạng phản hồi IPN
// ({"RspCode","Message"} đúng hoa/thường) và DTO trang return. Không chứa nghiệp vụ.
public class VnPayIpnResult
{
    public string RspCode { get; set; } = null!;

    public string Message { get; set; } = null!;
}

public class VnPayReturnResultDto
{
    public bool IsSignatureValid { get; set; }

    public int? OrderId { get; set; }

    public int? AfterSaleId { get; set; }

    // Trạng thái theo DB (chỉ IPN có chữ ký mới cập nhật được)
    public PaymentStatus? PaymentStatus { get; set; }

    public string? VnPayResponseCode { get; set; }
}

public interface IVnPayService
{
    // IPN server-to-server của VNPay: nguồn xác nhận thanh toán
    Task<VnPayIpnResult> HandleIpnAsync(IEnumerable<KeyValuePair<string, string>> query);

    // Redirect của trình duyệt: chỉ đọc trạng thái trong DB, không xác nhận thanh toán
    Task<VnPayReturnResultDto> GetReturnStatusAsync(IEnumerable<KeyValuePair<string, string>> query);
}

public class VnPayService : IVnPayService
{
    private readonly IOnlinePaymentService _payments;

    public VnPayService(IOnlinePaymentService payments)
    {
        _payments = payments;
    }

    // Mã trả về theo đặc tả VNPay: 00 thành công, 01 không tìm thấy giao dịch,
    // 02 đã xác nhận trước đó, 04 sai số tiền, 97 sai chữ ký, 99 lỗi khác (VNPay gửi lại).
    public async Task<VnPayIpnResult> HandleIpnAsync(IEnumerable<KeyValuePair<string, string>> query) =>
        await _payments.HandleCallbackAsync(VnPayPaymentProvider.ProviderCode, query) switch
        {
            PaymentCallbackOutcome.Confirmed => Result("00", "Confirm Success"),
            PaymentCallbackOutcome.AlreadyProcessed => Result("02", "Order already confirmed"),
            PaymentCallbackOutcome.InvalidSignature => Result("97", "Invalid signature"),
            PaymentCallbackOutcome.TransactionNotFound => Result("01", "Order not found"),
            PaymentCallbackOutcome.AmountMismatch => Result("04", "invalid amount"),
            PaymentCallbackOutcome.NotConfigured => Result("99", "Merchant not configured"),
            _ => Result("99", "Unknown error")
        };

    public async Task<VnPayReturnResultDto> GetReturnStatusAsync(IEnumerable<KeyValuePair<string, string>> query)
    {
        var status = await _payments.GetReturnStatusAsync(VnPayPaymentProvider.ProviderCode, query);

        return new VnPayReturnResultDto
        {
            IsSignatureValid = status.IsSignatureValid,
            OrderId = status.OrderId,
            AfterSaleId = status.AfterSaleId,
            PaymentStatus = status.PaymentStatus,
            VnPayResponseCode = status.ProviderResponseCode
        };
    }

    private static VnPayIpnResult Result(string code, string message) => new() { RspCode = code, Message = message };
}
