using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Workflows;

// eSMS adapter: đúng tên trường eSMS đọc (PascalCase — live 2026-10-29: camelCase bị trả 101 "Authorize Failed"), sandbox mặc định bật,
// RequestId chống trùng, CodeResult 100 = nhận; mã khác / thiếu cấu hình → không nhận (không ném lỗi, không ghi khóa ra log).
public class ESmsOtpSenderTests
{
    private sealed class StubHandler(string responseJson) : HttpMessageHandler
    {
        public string? Body { get; private set; }
        public Uri? Uri { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            (Uri, Body) = (request.RequestUri, await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(responseJson, Encoding.UTF8, "application/json") };
        }
    }

    private static (ESmsOtpSender Sender, StubHandler Handler) Create(string responseJson, ESmsOptions? options = null)
    {
        var handler = new StubHandler(responseJson);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://rest.esms.vn/MainService.svc/json/") };
        return (new ESmsOtpSender(http, Options.Create(options ?? new ESmsOptions { ApiKey = "AK", SecretKey = "SK", Brandname = "SHOP" }),
            NullLogger<ESmsOtpSender>.Instance), handler);
    }

    [Fact]
    public async Task Sends_the_exact_esms_fields_in_sandbox_and_accepts_code_100()
    {
        var (sender, handler) = Create("""{"CodeResult":"100","SMSID":"abc-1","CountRegenerate":0}""");
        var result = await sender.SendAsync("0977000111", "123456 la ma", "otp-7");

        Assert.Equal((true, "abc-1"), (result.Accepted, result.ProviderMessageId));
        Assert.EndsWith("/SendMultipleMessage_V4_post_json/", handler.Uri!.AbsolutePath);
        using var body = JsonDocument.Parse(handler.Body!);
        var root = body.RootElement;
        foreach (var (name, value) in new[] { ("ApiKey", "AK"), ("SecretKey", "SK"), ("Phone", "0977000111"), ("Content", "123456 la ma"),
                     ("Brandname", "SHOP"), ("SmsType", "2"), ("IsUnicode", "0"), ("Sandbox", "1"), ("RequestId", "otp-7") })
            Assert.Equal(value, root.GetProperty(name).GetString());
        Assert.False(root.TryGetProperty("apiKey", out _));
    }

    [Fact]
    public async Task Rejected_or_unconfigured_sends_are_not_accepted()
    {
        var (sender, _) = Create("""{"CodeResult":"104","ErrorMessage":"Brand name code is not exist"}""");
        var rejected = await sender.SendAsync("0977000111", "x", "otp-8");
        Assert.False(rejected.Accepted);
        Assert.Contains("104", rejected.Error);

        var (unconfigured, handler) = Create("{}", new ESmsOptions());
        Assert.False((await unconfigured.SendAsync("0977000111", "x", "otp-9")).Accepted);
        Assert.Null(handler.Body);   // không gọi eSMS khi thiếu khóa
    }
}
