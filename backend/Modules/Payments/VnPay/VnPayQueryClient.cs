using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

// Kết quả QueryDR đã kiểm chữ ký. IsTrusted = false: lỗi mạng/timeout/HTTP, JSON hỏng, sai chữ ký
// hoặc không khớp giao dịch hỏi → caller coi là "chưa chắc chắn", không được dùng các field còn lại.
public sealed class VnPayQueryDrResponse
{
    public bool IsTrusted { get; init; }

    public string? FailureReason { get; init; }

    public string ResponseCode { get; init; } = string.Empty;

    public string TxnRef { get; init; } = string.Empty;

    public string Amount { get; init; } = string.Empty;

    public string TransactionNo { get; init; } = string.Empty;

    public string TransactionType { get; init; } = string.Empty;

    public string TransactionStatus { get; init; } = string.Empty;

    public static VnPayQueryDrResponse Untrusted(string reason) =>
        new() { IsTrusted = false, FailureReason = reason };
}

// Lệnh hoàn tiền (vnp_Command = refund) cho giao dịch thanh toán gốc
public sealed class VnPayRefundCommand
{
    // vnp_RequestId: do caller sinh và đã lưu DB trước khi gọi (≤ 32 ký tự, duy nhất trong ngày)
    public required string RequestId { get; init; }
    public required PaymentTransaction Transaction { get; init; }
    // VND (đơn vị chính); client nhân 100
    public required decimal Amount { get; init; }
    // true → vnp_TransactionType 02 (toàn phần), false → 03 (một phần)
    public required bool IsFullRefund { get; init; }
    public required string CreatedBy { get; init; }
    public required string OrderInfo { get; init; }
}

// Kết quả refund đã kiểm chữ ký. IsTrusted = false: lỗi mạng/timeout/HTTP, JSON hỏng, sai chữ ký, không khớp
// giao dịch → KHÔNG kết luận được (cổng có thể đã nhận lệnh): caller chỉ được đối soát, không gửi lại.
public sealed class VnPayRefundResponse
{
    public bool IsTrusted { get; init; }
    public string? FailureReason { get; init; }
    public string ResponseCode { get; init; } = string.Empty;
    public string Amount { get; init; } = string.Empty;
    public string TransactionNo { get; init; } = string.Empty;
    public string TransactionType { get; init; } = string.Empty;
    public string TransactionStatus { get; init; } = string.Empty;

    public static VnPayRefundResponse Untrusted(string reason) =>
        new() { IsTrusted = false, FailureReason = reason };
}

public interface IVnPayQueryClient
{
    // Truy vấn trạng thái 1 giao dịch thanh toán (vnp_TxnRef = PaymentTransaction.Id) tại VNPay
    Task<VnPayQueryDrResponse> QueryAsync(
        PaymentTransaction transaction,
        CancellationToken cancellationToken = default);

    // Gửi ĐÚNG 1 lệnh hoàn tiền. Không retry (kể cả timeout): caller đối soát bằng QueryAsync.
    Task<VnPayRefundResponse> RefundAsync(
        VnPayRefundCommand command,
        CancellationToken cancellationToken = default);
}

// QueryDR (vnp_Command = querydr) theo đặc tả VNPay "API truy vấn và hoàn tiền":
// POST JSON tới merchant_webapi/api/transaction; checksum = HMAC-SHA512(HashSecret) trên các giá trị
// nối bằng '|' theo đúng thứ tự đặc tả (không sắp xếp, không URL-encode như URL thanh toán).
// Không log HashSecret, chữ ký hay body.
public class VnPayQueryClient : IVnPayQueryClient
{
    public const string Command = "querydr";

    // Merchant API của VNPay (sau WAF) trả 403 cho request không có User-Agent (HttpClient .NET mặc định
    // không gửi) — kiểm chứng trên sandbox 2026-10-14
    public const string UserAgent = "ecommerce-backend-querydr/1.0";

    private readonly HttpClient _httpClient;
    private readonly VnPayOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<VnPayQueryClient> _logger;

    public VnPayQueryClient(
        HttpClient httpClient,
        IOptions<VnPayOptions> options,
        TimeProvider timeProvider,
        ILogger<VnPayQueryClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // Thứ tự checksum request: RequestId|Version|Command|TmnCode|TxnRef|TransactionDate|CreateDate|IpAddr|OrderInfo
    public static string RequestHashData(IReadOnlyDictionary<string, string> request) =>
        string.Join("|",
            request["vnp_RequestId"],
            request["vnp_Version"],
            request["vnp_Command"],
            request["vnp_TmnCode"],
            request["vnp_TxnRef"],
            request["vnp_TransactionDate"],
            request["vnp_CreateDate"],
            request["vnp_IpAddr"],
            request["vnp_OrderInfo"]);

    // Thứ tự checksum response: ResponseId|Command|ResponseCode|Message|TmnCode|TxnRef|Amount|BankCode|
    // PayDate|TransactionNo|TransactionType|TransactionStatus|OrderInfo|PromotionCode|PromotionAmount
    // (field không có → chuỗi rỗng)
    public static string ResponseHashData(IReadOnlyDictionary<string, string> response)
    {
        string Get(string key) => response.GetValueOrDefault(key) ?? string.Empty;

        return string.Join("|",
            Get("vnp_ResponseId"),
            Get("vnp_Command"),
            Get("vnp_ResponseCode"),
            Get("vnp_Message"),
            Get("vnp_TmnCode"),
            Get("vnp_TxnRef"),
            Get("vnp_Amount"),
            Get("vnp_BankCode"),
            Get("vnp_PayDate"),
            Get("vnp_TransactionNo"),
            Get("vnp_TransactionType"),
            Get("vnp_TransactionStatus"),
            Get("vnp_OrderInfo"),
            Get("vnp_PromotionCode"),
            Get("vnp_PromotionAmount"));
    }

    public const string RefundCommand = "refund";

    // Thứ tự checksum request refund: RequestId|Version|Command|TmnCode|TransactionType|TxnRef|Amount|
    // TransactionNo|TransactionDate|CreateBy|CreateDate|IpAddr|OrderInfo (đặc tả VNPay, đọc 2026-10-14)
    public static string RefundRequestHashData(IReadOnlyDictionary<string, string> request) =>
        string.Join("|",
            request["vnp_RequestId"],
            request["vnp_Version"],
            request["vnp_Command"],
            request["vnp_TmnCode"],
            request["vnp_TransactionType"],
            request["vnp_TxnRef"],
            request["vnp_Amount"],
            request["vnp_TransactionNo"],
            request["vnp_TransactionDate"],
            request["vnp_CreateBy"],
            request["vnp_CreateDate"],
            request["vnp_IpAddr"],
            request["vnp_OrderInfo"]);

    // Thứ tự checksum response refund: ResponseId|Command|ResponseCode|Message|TmnCode|TxnRef|Amount|BankCode|
    // PayDate|TransactionNo|TransactionType|TransactionStatus|OrderInfo (không có PromotionCode/Amount như QueryDR)
    public static string RefundResponseHashData(IReadOnlyDictionary<string, string> response)
    {
        string Get(string key) => response.GetValueOrDefault(key) ?? string.Empty;

        return string.Join("|",
            Get("vnp_ResponseId"),
            Get("vnp_Command"),
            Get("vnp_ResponseCode"),
            Get("vnp_Message"),
            Get("vnp_TmnCode"),
            Get("vnp_TxnRef"),
            Get("vnp_Amount"),
            Get("vnp_BankCode"),
            Get("vnp_PayDate"),
            Get("vnp_TransactionNo"),
            Get("vnp_TransactionType"),
            Get("vnp_TransactionStatus"),
            Get("vnp_OrderInfo"));
    }

    // vnp_TransactionDate phải trùng vnp_CreateDate của URL thanh toán (GMT+7)
    public static string FormatVnTime(DateTime utc) =>
        utc.AddHours(7).ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);

    public async Task<VnPayQueryDrResponse> QueryAsync(
        PaymentTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
            return VnPayQueryDrResponse.Untrusted("not configured");

        var txnRef = transaction.Id.ToString(CultureInfo.InvariantCulture);

        var request = new Dictionary<string, string>
        {
            ["vnp_RequestId"] = Guid.NewGuid().ToString("N"),
            ["vnp_Version"] = _options.Version,
            ["vnp_Command"] = Command,
            ["vnp_TmnCode"] = _options.TmnCode,
            ["vnp_TxnRef"] = txnRef,
            ["vnp_OrderInfo"] = $"Truy van giao dich {txnRef}",
            ["vnp_TransactionDate"] = FormatVnTime(transaction.CreatedAt),
            ["vnp_CreateDate"] = FormatVnTime(_timeProvider.GetUtcNow().UtcDateTime),
            ["vnp_IpAddr"] = string.IsNullOrWhiteSpace(_options.ServerIpAddress) ? "127.0.0.1" : _options.ServerIpAddress
        };

        request["vnp_SecureHash"] = VnPaySignature.Sign(RequestHashData(request), _options.HashSecret);

        var (response, failure) = await PostAsync(request, cancellationToken);

        if (response == null)
            return Untrusted(txnRef, failure!);

        if (!IsSignatureValid(response, ResponseHashData(response)))
            return Untrusted(txnRef, UnverifiedReason(response));

        var responseTxnRef = response.GetValueOrDefault("vnp_TxnRef") ?? string.Empty;
        var responseCode = response.GetValueOrDefault("vnp_ResponseCode") ?? string.Empty;

        // Giao dịch tìm thấy (00) phải đúng TxnRef đã hỏi; mã khác nếu có TxnRef cũng phải khớp
        if ((responseCode == "00" || responseTxnRef.Length > 0) && responseTxnRef != txnRef)
            return Untrusted(txnRef, "vnp_TxnRef mismatch");

        if (response.GetValueOrDefault("vnp_TmnCode") is { Length: > 0 } tmnCode && tmnCode != _options.TmnCode)
            return Untrusted(txnRef, "vnp_TmnCode mismatch");

        return new VnPayQueryDrResponse
        {
            IsTrusted = true,
            ResponseCode = responseCode,
            TxnRef = responseTxnRef,
            Amount = response.GetValueOrDefault("vnp_Amount") ?? string.Empty,
            TransactionNo = response.GetValueOrDefault("vnp_TransactionNo") ?? string.Empty,
            TransactionType = response.GetValueOrDefault("vnp_TransactionType") ?? string.Empty,
            TransactionStatus = response.GetValueOrDefault("vnp_TransactionStatus") ?? string.Empty
        };
    }

    public async Task<VnPayRefundResponse> RefundAsync(
        VnPayRefundCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
            return VnPayRefundResponse.Untrusted("not configured");

        var txnRef = command.Transaction.Id.ToString(CultureInfo.InvariantCulture);
        var amount = (long)(command.Amount * 100);

        var request = new Dictionary<string, string>
        {
            ["vnp_RequestId"] = command.RequestId,
            ["vnp_Version"] = _options.Version,
            ["vnp_Command"] = RefundCommand,
            ["vnp_TmnCode"] = _options.TmnCode,
            ["vnp_TransactionType"] = command.IsFullRefund ? "02" : "03",
            ["vnp_TxnRef"] = txnRef,
            ["vnp_Amount"] = amount.ToString(CultureInfo.InvariantCulture),
            ["vnp_OrderInfo"] = command.OrderInfo,
            // Tùy chọn theo đặc tả; có thì gửi (mã VNPay của giao dịch thanh toán gốc)
            ["vnp_TransactionNo"] = command.Transaction.ProviderTransactionId ?? string.Empty,
            ["vnp_TransactionDate"] = FormatVnTime(command.Transaction.CreatedAt),
            ["vnp_CreateBy"] = command.CreatedBy,
            ["vnp_CreateDate"] = FormatVnTime(_timeProvider.GetUtcNow().UtcDateTime),
            ["vnp_IpAddr"] = string.IsNullOrWhiteSpace(_options.ServerIpAddress) ? "127.0.0.1" : _options.ServerIpAddress
        };

        request["vnp_SecureHash"] = VnPaySignature.Sign(RefundRequestHashData(request), _options.HashSecret);

        var (response, failure) = await PostAsync(request, cancellationToken);

        VnPayRefundResponse Fail(string reason)
        {
            _logger.LogWarning("VNPay refund giao dịch {TxnRef}: kết quả không dùng được ({Reason}).", txnRef, reason);
            return VnPayRefundResponse.Untrusted(reason);
        }

        if (response == null)
            return Fail(failure!);

        if (!IsSignatureValid(response, RefundResponseHashData(response)))
            return Fail(UnverifiedReason(response));

        var responseTxnRef = response.GetValueOrDefault("vnp_TxnRef") ?? string.Empty;
        var responseCode = response.GetValueOrDefault("vnp_ResponseCode") ?? string.Empty;

        if ((responseCode == "00" || responseTxnRef.Length > 0) && responseTxnRef != txnRef)
            return Fail("vnp_TxnRef mismatch");

        if (response.GetValueOrDefault("vnp_TmnCode") is { Length: > 0 } tmnCode && tmnCode != _options.TmnCode)
            return Fail("vnp_TmnCode mismatch");

        return new VnPayRefundResponse
        {
            IsTrusted = true,
            ResponseCode = responseCode,
            Amount = response.GetValueOrDefault("vnp_Amount") ?? string.Empty,
            TransactionNo = response.GetValueOrDefault("vnp_TransactionNo") ?? string.Empty,
            TransactionType = response.GetValueOrDefault("vnp_TransactionType") ?? string.Empty,
            TransactionStatus = response.GetValueOrDefault("vnp_TransactionStatus") ?? string.Empty
        };
    }

    // POST JSON tới merchant API. (null, lý do) khi không đọc được response; không retry.
    private async Task<(Dictionary<string, string>? Response, string? Failure)> PostAsync(
        Dictionary<string, string> request,
        CancellationToken cancellationToken)
    {
        try
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, _options.ApiUrl)
            {
                Content = JsonContent.Create(request)
            };
            httpRequest.Headers.UserAgent.ParseAdd(UserAgent);

            using var httpResponse = await _httpClient.SendAsync(httpRequest, cancellationToken);

            if (!httpResponse.IsSuccessStatusCode)
                return (null, $"HTTP {(int)httpResponse.StatusCode}");

            await using var stream = await httpResponse.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return (null, "response is not a JSON object");

            return (document.RootElement.EnumerateObject()
                .ToDictionary(x => x.Name, x => ValueOf(x.Value), StringComparer.Ordinal), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            // HttpClient.Timeout
            return (null, "timeout");
        }
        catch (HttpRequestException ex)
        {
            return (null, $"network error ({ex.HttpRequestError})");
        }
        catch (JsonException)
        {
            return (null, "invalid JSON");
        }
    }

    private bool IsSignatureValid(IReadOnlyDictionary<string, string> response, string hashData)
    {
        var received = response.GetValueOrDefault(VnPaySignature.SecureHashKey);

        if (string.IsNullOrWhiteSpace(received))
            return false;

        var expected = VnPaySignature.Sign(hashData, _options.HashSecret);

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(received.ToLowerInvariant()));
    }

    // Hai trường hợp khác nhau cho người đối soát: cổng trả lỗi KHÔNG ký (vd. sandbox trả 99 "Unexpected error" cho mọi
    // request, kể cả checksum sai — kiểm chứng 2026-11-04) và có chữ ký nhưng SAI (có thể bị sửa trên đường đi).
    // Cả hai đều không được tin. Message của cổng là chữ bên ngoài: cắt ngắn, bỏ ký tự điều khiển.
    public static string UnverifiedReason(IReadOnlyDictionary<string, string> response)
    {
        var code = response.GetValueOrDefault("vnp_ResponseCode") ?? "?";
        if (!string.IsNullOrWhiteSpace(response.GetValueOrDefault(VnPaySignature.SecureHashKey)))
            return $"invalid signature (vnp_ResponseCode {code})";

        var message = new string((response.GetValueOrDefault("vnp_Message") ?? string.Empty)
            .Where(c => !char.IsControl(c)).Take(60).ToArray()).Trim();
        return message.Length > 0
            ? $"unsigned gateway error (vnp_ResponseCode {code}: {message})"
            : $"unsigned gateway error (vnp_ResponseCode {code})";
    }

    private VnPayQueryDrResponse Untrusted(string txnRef, string reason)
    {
        _logger.LogWarning("VNPay QueryDR giao dịch {TxnRef}: kết quả không dùng được ({Reason}).", txnRef, reason);
        return VnPayQueryDrResponse.Untrusted(reason);
    }

    private static string ValueOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
        _ => element.GetRawText()
    };
}
