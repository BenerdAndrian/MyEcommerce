using System.Globalization;
using Microsoft.Extensions.Options;

// Adapter VNPay (PAY 2.1.0, sandbox mặc định): ký URL thanh toán, xác thực IPN/return (HMAC-SHA512 trên query
// đã sắp xếp), diễn giải QueryDR theo đặc tả "API truy vấn và hoàn tiền". Không chứa nghiệp vụ đơn hàng.
public class VnPayPaymentProvider : IPaymentProvider
{
    public const string ProviderCode = "VNPAY";

    private readonly VnPayOptions _options;
    private readonly IVnPayQueryClient _queryClient;
    private readonly ILogger<VnPayPaymentProvider> _logger;

    public VnPayPaymentProvider(
        IOptions<VnPayOptions> options,
        IVnPayQueryClient queryClient,
        ILogger<VnPayPaymentProvider> logger)
    {
        _options = options.Value;
        _queryClient = queryClient;
        _logger = logger;
    }

    public string Code => ProviderCode;

    public bool IsConfigured => _options.IsConfigured;

    public int LinkLifetimeMinutes => _options.ExpireMinutes;

    // VNPay nhận VND nguyên (vnp_Amount = số tiền x100)
    public string? ValidateAmount(decimal amount, string currency) =>
        !string.Equals(currency, "VND", StringComparison.OrdinalIgnoreCase)
            ? "VNPay chỉ nhận thanh toán bằng VND."
            : amount <= 0 || amount != decimal.Truncate(amount)
                ? "Số tiền thanh toán không hợp lệ cho VNPay (phải là VND nguyên)."
                : null;

    public string BuildPaymentLink(PaymentLinkRequest request)
    {
        // VNPay dùng giờ Việt Nam (GMT+7)
        var parameters = new Dictionary<string, string>
        {
            ["vnp_Version"] = _options.Version,
            ["vnp_Command"] = "pay",
            ["vnp_TmnCode"] = _options.TmnCode,
            ["vnp_Amount"] = ((long)(request.Amount * 100)).ToString(CultureInfo.InvariantCulture),
            ["vnp_CurrCode"] = "VND",
            ["vnp_TxnRef"] = request.Transaction.Id.ToString(CultureInfo.InvariantCulture),
            ["vnp_OrderInfo"] = request.Description,
            ["vnp_OrderType"] = "other",
            ["vnp_Locale"] = "vn",
            ["vnp_ReturnUrl"] = _options.ReturnUrl,
            ["vnp_IpAddr"] = string.IsNullOrWhiteSpace(request.ClientIp) ? "127.0.0.1" : request.ClientIp,
            ["vnp_CreateDate"] = VnPayQueryClient.FormatVnTime(request.CreatedAtUtc),
            ["vnp_ExpireDate"] = VnPayQueryClient.FormatVnTime(request.ExpiresAtUtc)
        };

        var query = VnPaySignature.BuildQuery(parameters);
        var secureHash = VnPaySignature.Sign(query, _options.HashSecret);

        return $"{_options.BaseUrl}?{query}&{VnPaySignature.SecureHashKey}={secureHash}";
    }

    public ProviderCallback ParseCallback(IReadOnlyList<KeyValuePair<string, string>> parameters)
    {
        if (!_options.IsConfigured || !VnPaySignature.Verify(parameters, _options.HashSecret))
            return new ProviderCallback { IsAuthentic = false };

        var values = parameters.ToDictionary(x => x.Key, x => x.Value);

        return new ProviderCallback
        {
            IsAuthentic = true,
            TransactionId = int.TryParse(values.GetValueOrDefault("vnp_TxnRef"), out var txnRef) ? txnRef : null,
            Amount = long.TryParse(values.GetValueOrDefault("vnp_Amount"), NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
                ? minor / 100m
                : null,
            IsSuccess =
                values.GetValueOrDefault("vnp_ResponseCode") == "00" &&
                values.GetValueOrDefault("vnp_TransactionStatus") == "00",
            ProviderTransactionNo = values.GetValueOrDefault("vnp_TransactionNo"),
            ResponseCode = values.GetValueOrDefault("vnp_ResponseCode")
        };
    }

    // QueryDR: 00 + status 00 + type 01 → Paid (số tiền để caller so); 91, status 02/04, 01 sau khi link hết hạn
    // → NotPaid; còn lại (không tin được, 02/03/94/97/99, status 05/06/07/09, type khác) → Unknown
    public async Task<ProviderPaymentStatus> QueryPaymentAsync(
        PaymentTransaction transaction,
        DateTime linkExpiresAt,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var response = await _queryClient.QueryAsync(transaction, cancellationToken);

        if (!response.IsTrusted)
            return Unknown(response.FailureReason ?? "untrusted response");

        if (response.ResponseCode == "91")
            return new(ProviderPaymentState.NotPaid, "vnp_ResponseCode 91 (not found)");

        if (response.ResponseCode != "00")
        {
            _logger.LogWarning(
                "VNPay QueryDR giao dịch {TxnRef}: vnp_ResponseCode {ResponseCode}.",
                transaction.Id,
                response.ResponseCode);
            return Unknown($"vnp_ResponseCode {response.ResponseCode}");
        }

        switch (response.TransactionStatus)
        {
            case "00":
                break;

            case "02":
            case "04":
                return new(ProviderPaymentState.NotPaid, $"vnp_TransactionStatus {response.TransactionStatus}");

            case "01":
                // Chưa hoàn tất: chỉ coi là bỏ dở khi link thanh toán đã hết hạn
                return utcNow >= linkExpiresAt
                    ? new(ProviderPaymentState.NotPaid, "vnp_TransactionStatus 01, payment link expired")
                    : Unknown("vnp_TransactionStatus 01, payment link still open");

            default:
                // 05/06/09 (hoàn tiền), 07 (nghi gian lận), mã lạ: cần người xem
                _logger.LogWarning(
                    "VNPay QueryDR giao dịch {TxnRef}: vnp_TransactionStatus {Status}.",
                    transaction.Id,
                    response.TransactionStatus);
                return Unknown($"vnp_TransactionStatus {response.TransactionStatus}");
        }

        if (response.TransactionType.Length > 0 && response.TransactionType != "01")
        {
            _logger.LogWarning(
                "VNPay QueryDR giao dịch {TxnRef}: vnp_TransactionType {Type} không phải thanh toán.",
                transaction.Id,
                response.TransactionType);
            return Unknown($"vnp_TransactionType {response.TransactionType}");
        }

        decimal? amount = long.TryParse(response.Amount, NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
            ? minor / 100m
            : null;

        return new(
            ProviderPaymentState.Paid,
            "paid at VNPay",
            amount,
            response.TransactionNo.Length > 0 ? response.TransactionNo : null);
    }

    public Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("VNPay refund API chưa tích hợp.");

    public Task<ProviderRefundResult> QueryRefundAsync(ProviderRefundRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("VNPay refund API chưa tích hợp.");

    private static ProviderPaymentStatus Unknown(string reason) => new(ProviderPaymentState.Unknown, reason);
}
