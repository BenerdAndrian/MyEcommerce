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
                : amount < _options.MinAmount || amount > _options.MaxAmount
                    ? $"VNPay chỉ nhận giao dịch từ {_options.MinAmount:N0} đến {_options.MaxAmount:N0} VND."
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

    // Refund (đặc tả "API truy vấn và hoàn tiền", đọc 2026-10-14). Diễn giải:
    // - không tin được (timeout, HTTP, sai chữ ký...) → Unknown: lệnh có thể đã tới cổng, chỉ đối soát.
    // - 00: status 00 + đúng số tiền → Completed (tham chiếu = vnp_TransactionNo của giao dịch hoàn);
    //   05/06 → Accepted (VNPay/ngân hàng đang xử lý); 09 → Rejected; còn lại → Unknown.
    // - 02/03/91/95/97 (đã ký) → Rejected: cổng từ chối, chắc chắn không có tiền đi.
    // - 94 (đã có yêu cầu hoàn trước đó, đang xử lý), 99, mã lạ → Unknown.
    public async Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request.Currency, "VND", StringComparison.OrdinalIgnoreCase) ||
            request.Amount <= 0 ||
            request.Amount != decimal.Truncate(request.Amount))
        {
            // Chưa gọi cổng: chắc chắn không có tiền đi
            return new(ProviderRefundState.Rejected, "VNPay chỉ hoàn VND nguyên dương");
        }

        var response = await _queryClient.RefundAsync(new VnPayRefundCommand
        {
            RequestId = request.RequestId,
            Transaction = request.Transaction,
            Amount = request.Amount,
            IsFullRefund = request.IsFullRefund,
            CreatedBy = request.CreatedBy,
            OrderInfo = request.Reason
        }, cancellationToken);

        if (!response.IsTrusted)
            return new(ProviderRefundState.Unknown, response.FailureReason ?? "untrusted response");

        switch (response.ResponseCode)
        {
            case "00":
                return InterpretRefundStatus(
                    response.TransactionStatus,
                    response.Amount,
                    request.Amount,
                    response.TransactionNo,
                    "refund");

            case "02":
            case "03":
            case "91":
            case "95":
            case "97":
                return new(ProviderRefundState.Rejected, $"vnp_ResponseCode {response.ResponseCode}");

            default:
                _logger.LogWarning(
                    "VNPay refund giao dịch {TxnRef}: vnp_ResponseCode {ResponseCode}.",
                    request.Transaction.Id,
                    response.ResponseCode);
                return new(ProviderRefundState.Unknown, $"vnp_ResponseCode {response.ResponseCode}");
        }
    }

    // Đối soát lệnh hoàn bằng QueryDR trên giao dịch gốc (chỉ đọc): kết luận chỉ khi VNPay báo giao dịch
    // hoàn (type 02/03) đúng số tiền. Type 01 (chưa thấy giao dịch hoàn) hay bất kỳ gì khác → Unknown:
    // không tự kết luận "không có hoàn" (lệnh có thể chưa được ghi), admin xem sau ngưỡng.
    public async Task<ProviderRefundResult> QueryRefundAsync(ProviderRefundRequest request, CancellationToken cancellationToken)
    {
        var response = await _queryClient.QueryAsync(request.Transaction, cancellationToken);

        if (!response.IsTrusted)
            return new(ProviderRefundState.Unknown, response.FailureReason ?? "untrusted response");

        if (response.ResponseCode != "00")
            return new(ProviderRefundState.Unknown, $"querydr vnp_ResponseCode {response.ResponseCode}");

        if (response.TransactionType is not ("02" or "03"))
        {
            return new(
                ProviderRefundState.Unknown,
                $"querydr vnp_TransactionType {response.TransactionType} status {response.TransactionStatus}: chưa thấy giao dịch hoàn");
        }

        return InterpretRefundStatus(
            response.TransactionStatus,
            response.Amount,
            request.Amount,
            response.TransactionNo,
            "querydr");
    }

    private ProviderRefundResult InterpretRefundStatus(
        string transactionStatus,
        string providerAmount,
        decimal expectedAmount,
        string transactionNo,
        string source)
    {
        var amountMatches =
            long.TryParse(providerAmount, NumberStyles.None, CultureInfo.InvariantCulture, out var minor) &&
            minor == (long)(expectedAmount * 100);

        switch (transactionStatus)
        {
            case "00" when amountMatches:
                return new(
                    ProviderRefundState.Completed,
                    $"{source} status 00",
                    transactionNo.Length > 0 ? transactionNo : null);

            case "05":
            case "06":
                return new(ProviderRefundState.Accepted, $"{source} status {transactionStatus}");

            case "09":
                return new(ProviderRefundState.Rejected, $"{source} status 09 (refund rejected)");

            default:
                _logger.LogWarning(
                    "VNPay {Source}: status {Status}, amount matches {AmountMatches} → chưa kết luận hoàn tiền.",
                    source,
                    transactionStatus,
                    amountMatches);
                return new(
                    ProviderRefundState.Unknown,
                    $"{source} status {transactionStatus}{(amountMatches ? string.Empty : ", amount mismatch")}");
        }
    }

    private static ProviderPaymentStatus Unknown(string reason) => new(ProviderPaymentState.Unknown, reason);
}
