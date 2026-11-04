using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using backend.Tests.Fakes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace backend.Tests.Payments;

// QueryDR ở mức HTTP (handler giả, không gọi VNPay): checksum request/response theo đặc tả, lỗi mạng/timeout/
// chữ ký → kết quả không tin cậy, không log secret.
public class VnPayQueryClientTests
{
    private const string Secret = "querydr-test-secret";
    private const string TmnCode = "TESTTMN1";
    private static readonly DateTime Now = new(2026, 10, 14, 5, 30, 0, DateTimeKind.Utc);

    private static readonly PaymentTransaction Transaction = new()
    {
        Id = 42,
        Amount = 150000m,
        CreatedAt = new DateTime(2026, 10, 14, 4, 0, 7, DateTimeKind.Utc),
        PaymentStatus = PaymentStatus.Pending
    };

    private readonly FakeVnPayApiHandler _api = new();
    private readonly CapturingLogger _logger = new();

    private VnPayQueryClient CreateClient(TimeSpan? timeout = null) =>
        new(
            new HttpClient(_api) { Timeout = timeout ?? TimeSpan.FromSeconds(5) },
            Options.Create(new VnPayOptions
            {
                TmnCode = TmnCode,
                HashSecret = Secret,
                ReturnUrl = "https://shop.invalid/return",
                ServerIpAddress = "10.0.0.5"
            }),
            new FixedTimeProvider(Now),
            _logger);

    private static string Hmac(string data) =>
        Convert.ToHexString(HMACSHA512.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(data))).ToLowerInvariant();

    [Fact]
    public async Task Request_is_posted_as_json_and_signed_over_the_documented_pipe_order()
    {
        _api.Reply(r => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(r, Secret, "91")));

        await CreateClient().QueryAsync(Transaction);

        var (uri, body) = Assert.Single(_api.Requests);
        Assert.Equal("https://sandbox.vnpayment.vn/merchant_webapi/api/transaction", uri!.ToString());
        Assert.Equal("querydr", body["vnp_Command"]);
        Assert.Equal("2.1.0", body["vnp_Version"]);
        Assert.Equal(TmnCode, body["vnp_TmnCode"]);
        Assert.Equal("42", body["vnp_TxnRef"]);
        // GMT+7: ngày tạo giao dịch gốc (= vnp_CreateDate của URL thanh toán) và thời điểm hỏi
        Assert.Equal("20261014110007", body["vnp_TransactionDate"]);
        Assert.Equal("20261014123000", body["vnp_CreateDate"]);
        Assert.Equal("10.0.0.5", body["vnp_IpAddr"]);
        Assert.Matches("^[0-9a-f]{32}$", body["vnp_RequestId"]);
        Assert.False(body.ContainsKey("vnp_TransactionNo"));

        var expected = Hmac(string.Join("|",
            body["vnp_RequestId"], "2.1.0", "querydr", TmnCode, "42",
            "20261014110007", "20261014123000", "10.0.0.5", body["vnp_OrderInfo"]));
        Assert.Equal(expected, body["vnp_SecureHash"]);
    }

    [Fact]
    public async Task Signed_success_response_is_trusted_and_parsed()
    {
        _api.Reply(r => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(r, Secret, "00", "00", "15000000")));

        var result = await CreateClient().QueryAsync(Transaction);

        Assert.True(result.IsTrusted);
        Assert.Equal("00", result.ResponseCode);
        Assert.Equal("00", result.TransactionStatus);
        Assert.Equal("15000000", result.Amount);
        Assert.Equal("14123456", result.TransactionNo);
        Assert.Equal("01", result.TransactionType);
    }

    [Fact]
    public async Task Response_checksum_uses_the_documented_field_order_and_numeric_json_values()
    {
        // Ký thủ công theo thứ tự đặc tả, vnp_Amount là số JSON, PromotionCode/Amount vắng mặt → rỗng
        _api.Reply(r =>
        {
            var data = string.Join("|", "R1", "querydr", "00", "OK", TmnCode, r["vnp_TxnRef"], "15000000", "NCB",
                "20261014120500", "14000001", "01", "00", r["vnp_OrderInfo"], "", "");
            return FakeVnPayApiHandler.Json(new Dictionary<string, object>
            {
                ["vnp_ResponseId"] = "R1", ["vnp_Command"] = "querydr", ["vnp_ResponseCode"] = "00", ["vnp_Message"] = "OK",
                ["vnp_TmnCode"] = TmnCode, ["vnp_TxnRef"] = r["vnp_TxnRef"], ["vnp_Amount"] = 15000000,
                ["vnp_BankCode"] = "NCB", ["vnp_PayDate"] = "20261014120500", ["vnp_TransactionNo"] = "14000001",
                ["vnp_TransactionType"] = "01", ["vnp_TransactionStatus"] = "00", ["vnp_OrderInfo"] = r["vnp_OrderInfo"],
                ["vnp_SecureHash"] = Hmac(data).ToUpperInvariant()
            });
        });

        var result = await CreateClient().QueryAsync(Transaction);

        Assert.True(result.IsTrusted);
        Assert.Equal("15000000", result.Amount);
    }

    [Fact]
    public async Task Tampered_unsigned_or_mismatched_responses_are_not_trusted()
    {
        var client = CreateClient();

        _api.Reply(r =>
        {
            var fields = FakeVnPayApiHandler.QueryDrResult(r, Secret, "00", "00", "15000000");
            fields["vnp_TransactionStatus"] = "00";
            fields["vnp_Amount"] = "100";
            return FakeVnPayApiHandler.Json(fields);
        });
        Assert.False((await client.QueryAsync(Transaction)).IsTrusted);

        _api.Reply(r =>
        {
            var fields = FakeVnPayApiHandler.QueryDrResult(r, Secret, "91");
            fields.Remove(VnPaySignature.SecureHashKey);
            return FakeVnPayApiHandler.Json(fields);
        });
        Assert.False((await client.QueryAsync(Transaction)).IsTrusted);

        // Lỗi KHÔNG ký của cổng (sandbox 2026-11-04 trả đúng 2 field này cho mọi request) ≠ chữ ký sai: lý do phải phân biệt
        _api.Reply(_ => FakeVnPayApiHandler.Json(new Dictionary<string, string> { ["vnp_ResponseCode"] = "99", ["vnp_Message"] = "Unexpected error" }));
        var unsigned = await client.QueryAsync(Transaction);
        Assert.False(unsigned.IsTrusted);
        Assert.Equal("unsigned gateway error (vnp_ResponseCode 99: Unexpected error)", unsigned.FailureReason);

        _api.Reply(r => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(r, "other-secret", "00", "00", "15000000")));
        var forged = await client.QueryAsync(Transaction);
        Assert.False(forged.IsTrusted);
        Assert.Equal("invalid signature (vnp_ResponseCode 00)", forged.FailureReason);

        _api.Reply(r =>
        {
            var fields = FakeVnPayApiHandler.QueryDrResult(r, Secret, "00", "00", "15000000");
            fields["vnp_TxnRef"] = "43";
            return FakeVnPayApiHandler.Json(FakeVnPayApiHandler.Sign(fields, Secret));
        });
        Assert.False((await client.QueryAsync(Transaction)).IsTrusted);
    }

    [Fact]
    public async Task Http_errors_timeouts_network_failures_and_bad_json_are_not_trusted()
    {
        _api.Reply(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        Assert.Equal("HTTP 500", (await CreateClient().QueryAsync(Transaction)).FailureReason);

        _api.Reply(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") });
        Assert.Equal("invalid JSON", (await CreateClient().QueryAsync(Transaction)).FailureReason);

        _api.Responder = (_, _) => throw new HttpRequestException("connection refused", null, null);
        Assert.False((await CreateClient().QueryAsync(Transaction)).IsTrusted);

        _api.Responder = async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };
        Assert.Equal("timeout", (await CreateClient(TimeSpan.FromMilliseconds(200)).QueryAsync(Transaction)).FailureReason);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_swallowed()
    {
        _api.Responder = async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateClient().QueryAsync(Transaction, cts.Token));
    }

    [Fact]
    public async Task Logs_never_contain_the_secret_or_checksums()
    {
        string? sentHash = null;
        _api.Reply(r =>
        {
            sentHash = r["vnp_SecureHash"];
            var fields = FakeVnPayApiHandler.QueryDrResult(r, "other-secret", "00", "00", "15000000");
            return FakeVnPayApiHandler.Json(fields);
        });

        await CreateClient().QueryAsync(Transaction);

        Assert.NotEmpty(_logger.Messages);
        Assert.DoesNotContain(_logger.Messages, m => m.Contains(Secret) || m.Contains(sentHash!));
    }

    [Fact]
    public async Task Not_configured_never_calls_the_network()
    {
        var client = new VnPayQueryClient(new HttpClient(_api), Options.Create(new VnPayOptions()), new FixedTimeProvider(Now), _logger);

        Assert.False((await client.QueryAsync(Transaction)).IsTrusted);
        Assert.False((await client.RefundAsync(RefundCommand(true))).IsTrusted);
        Assert.Empty(_api.Requests);
    }

    // ---------- refund (vnp_Command = refund) ----------

    private static readonly PaymentTransaction PaidTransaction = new()
    {
        Id = 43,
        Amount = 170900m,
        CreatedAt = new DateTime(2026, 10, 14, 4, 0, 7, DateTimeKind.Utc),
        PaymentStatus = PaymentStatus.Paid,
        ProviderTransactionId = "14600001"
    };

    private static VnPayRefundCommand RefundCommand(bool full, decimal amount = 170900m) => new()
    {
        RequestId = "0123456789abcdef0123456789abcdef",
        Transaction = PaidTransaction,
        Amount = amount,
        IsFullRefund = full,
        CreatedBy = "admin-1",
        OrderInfo = "Hoan tien yeu cau 1 don 3"
    };

    [Theory]
    [InlineData(true, "02")]
    [InlineData(false, "03")]
    public async Task Refund_request_is_signed_over_the_documented_pipe_order(bool full, string transactionType)
    {
        _api.Reply(r => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.RefundResult(r, Secret, "91")));

        await CreateClient().RefundAsync(RefundCommand(full, full ? 170900m : 50000m));

        var (uri, body) = Assert.Single(_api.Requests);
        Assert.Equal("https://sandbox.vnpayment.vn/merchant_webapi/api/transaction", uri!.ToString());
        Assert.Equal("refund", body["vnp_Command"]);
        Assert.Equal(transactionType, body["vnp_TransactionType"]);
        Assert.Equal("43", body["vnp_TxnRef"]);
        Assert.Equal(full ? "17090000" : "5000000", body["vnp_Amount"]);
        Assert.Equal("14600001", body["vnp_TransactionNo"]);
        Assert.Equal("20261014110007", body["vnp_TransactionDate"]);
        Assert.Equal("20261014123000", body["vnp_CreateDate"]);
        Assert.Equal("admin-1", body["vnp_CreateBy"]);
        Assert.Equal("0123456789abcdef0123456789abcdef", body["vnp_RequestId"]);

        var expected = Hmac(string.Join("|",
            "0123456789abcdef0123456789abcdef", "2.1.0", "refund", TmnCode, transactionType, "43",
            body["vnp_Amount"], "14600001", "20261014110007", "admin-1", "20261014123000", "10.0.0.5",
            "Hoan tien yeu cau 1 don 3"));
        Assert.Equal(expected, body["vnp_SecureHash"]);
    }

    [Fact]
    public async Task Signed_refund_response_is_trusted_and_parsed()
    {
        _api.Reply(r => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.RefundResult(r, Secret, "00", "00", transactionNo: "77009")));

        var result = await CreateClient().RefundAsync(RefundCommand(true));

        Assert.True(result.IsTrusted);
        Assert.Equal("00", result.ResponseCode);
        Assert.Equal("00", result.TransactionStatus);
        Assert.Equal("17090000", result.Amount);
        Assert.Equal("77009", result.TransactionNo);
    }

    [Fact]
    public async Task Unsigned_tampered_or_mismatched_refund_responses_are_not_trusted()
    {
        var client = CreateClient();

        _api.Reply(r => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.RefundResult(r, Secret, "00", "00", sign: false)));
        Assert.False((await client.RefundAsync(RefundCommand(true))).IsTrusted);

        _api.Reply(_ => FakeVnPayApiHandler.Json(new Dictionary<string, string> { ["vnp_ResponseCode"] = "99", ["vnp_Message"] = "Unexpected\nerror" }));
        var unsigned = await client.RefundAsync(RefundCommand(true));
        Assert.False(unsigned.IsTrusted);
        Assert.Equal("unsigned gateway error (vnp_ResponseCode 99: Unexpectederror)", unsigned.FailureReason);

        _api.Reply(r =>
        {
            var fields = FakeVnPayApiHandler.RefundResult(r, Secret, "00", "00");
            fields["vnp_Amount"] = "99999900";
            return FakeVnPayApiHandler.Json(fields);
        });
        Assert.False((await client.RefundAsync(RefundCommand(true))).IsTrusted);

        _api.Reply(r => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.RefundResult(r, "wrong-secret", "00", "00")));
        Assert.False((await client.RefundAsync(RefundCommand(true))).IsTrusted);

        _api.Reply(r =>
        {
            var copy = new Dictionary<string, string>(r) { ["vnp_TxnRef"] = "44" };
            return FakeVnPayApiHandler.Json(FakeVnPayApiHandler.RefundResult(copy, Secret, "00", "00"));
        });
        Assert.False((await client.RefundAsync(RefundCommand(true))).IsTrusted);

        // QueryDR checksum (có PromotionCode/Amount) không được nhận cho refund
        _api.Reply(r => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.Sign(
            FakeVnPayApiHandler.RefundResult(r, Secret, "00", "00", sign: false), Secret)));
        Assert.False((await client.RefundAsync(RefundCommand(true))).IsTrusted);
    }

    [Fact]
    public async Task Refund_http_error_and_timeout_are_not_trusted_and_never_retried()
    {
        _api.Reply(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        Assert.False((await CreateClient().RefundAsync(RefundCommand(true))).IsTrusted);
        Assert.Single(_api.Requests);

        _api.Requests.Clear();
        _api.Responder = async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };
        var timedOut = await CreateClient(TimeSpan.FromMilliseconds(200)).RefundAsync(RefundCommand(true));
        Assert.False(timedOut.IsTrusted);
        Assert.Equal("timeout", timedOut.FailureReason);
        Assert.Single(_api.Requests);
    }

    private sealed class CapturingLogger : ILogger<VnPayQueryClient>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception) + exception);
    }
}
