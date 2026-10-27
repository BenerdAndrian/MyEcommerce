using System.Net;
using System.Security.Cryptography;
using System.Text;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace backend.Tests.Payments;

// P2 SePay bước 1: webhook nhận biến động số dư — xác thực (API key / HMAC + chống phát lại), ghi đúng một lần theo id
// giao dịch, trả {"success": true}; chưa cấu hình → 503 (fail closed). Chạy qua HTTP thật của harness.
public class SePayWebhookTests
{
    private const string Key = "test-sepay-key";
    private const string Secret = "test-sepay-secret";

    private static string Body(long id, string type = "in", decimal amount = 150_000) =>
        $$"""{"id":{{id}},"gateway":"Vietcombank","transactionDate":"2026-10-27 10:00:00","accountNumber":"0123","subAccount":"","code":"POS123","content":"POS123 thanh toan","transferType":"{{type}}","description":"","transferAmount":{{amount}},"accumulated":0,"referenceCode":"FT1"}""";

    private static HttpRequestMessage Request(string body, Action<HttpRequestMessage>? headers = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/webhooks/sepay") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        headers?.Invoke(request);
        return request;
    }

    [Fact]
    public async Task Api_key_webhook_records_each_transaction_once()
    {
        await using var app = await AppHarness.StartHttpAsync(new Dictionary<string, string?> { ["SePay:WebhookApiKey"] = Key });

        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Http.SendAsync(Request(Body(1)))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Http.SendAsync(Request(Body(1), r => r.Headers.TryAddWithoutValidation("Authorization", "Apikey wrong")))).StatusCode);

        var ok = await app.Http.SendAsync(Request(Body(1), r => r.Headers.TryAddWithoutValidation("Authorization", $"Apikey {Key}")));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Contains("\"success\":true", await ok.Content.ReadAsStringAsync());
        // SePay gửi lại cùng id → vẫn 200, không ghi lần 2; tiền ra → bỏ qua
        Assert.Equal(HttpStatusCode.OK, (await app.Http.SendAsync(Request(Body(1), r => r.Headers.TryAddWithoutValidation("Authorization", $"Apikey {Key}")))).StatusCode);
        await app.Http.SendAsync(Request(Body(2, "out"), r => r.Headers.TryAddWithoutValidation("Authorization", $"Apikey {Key}")));
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Http.SendAsync(Request("not json", r => r.Headers.TryAddWithoutValidation("Authorization", $"Apikey {Key}")))).StatusCode);

        await using var db = app.CreateDbContext();
        var rows = await db.Set<BankTransferNotification>().AsNoTracking().OrderBy(x => x.ProviderTransactionId).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal((BankTransferStatus.Received, 150_000m, "POS123"), (rows[0].Status, rows[0].Amount, rows[0].Code));
        Assert.Equal(BankTransferStatus.Ignored, rows[1].Status);
    }

    [Fact]
    public async Task Hmac_webhook_checks_signature_and_timestamp()
    {
        await using var app = await AppHarness.StartHttpAsync(new Dictionary<string, string?> { ["SePay:WebhookAuth"] = "Hmac", ["SePay:WebhookSecret"] = Secret });
        var body = Body(10);
        HttpRequestMessage Signed(long timestamp, string secret) => Request(body, r =>
        {
            var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
            r.Headers.TryAddWithoutValidation("X-SePay-Signature", $"sha256={signature}");
            r.Headers.TryAddWithoutValidation("X-SePay-Timestamp", timestamp.ToString());
        });
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Http.SendAsync(Signed(now, "other-secret"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Http.SendAsync(Signed(now - 600, Secret))).StatusCode);   // quá 5 phút
        Assert.Equal(HttpStatusCode.OK, (await app.Http.SendAsync(Signed(now, Secret))).StatusCode);
    }

    [Fact]
    public async Task Unconfigured_webhook_fails_closed()
    {
        await using var app = await AppHarness.StartHttpAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await app.Http.SendAsync(Request(Body(1)))).StatusCode);
    }

    [Fact]
    public void Api_key_rule() =>
        Assert.False(SePayWebhookRules.ApiKeyMatches("Bearer " + Key, Key));
}
