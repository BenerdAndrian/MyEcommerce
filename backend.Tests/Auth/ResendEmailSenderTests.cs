using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Auth;

// Adapter Resend (s15) với HttpMessageHandler giả: đúng endpoint/header/body; lỗi API → exception (caller log);
// thiếu key → lỗi rõ ràng. Gửi thật: chỉ tới địa chỉ thử của Resend (delivered@resend.dev), xem docs.
public class ResendEmailSenderTests
{
    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? RequestBody { get; private set; }
        public long? ContentLength { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            ContentLength = request.Content?.Headers.ContentLength;
            RequestBody = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    // Qua interface: caller thật luôn dùng IEmailSender (hàm không đính kèm là hàm mặc định của interface)
    private static IEmailSender Create(Handler handler, string? apiKey = "re_test_key") =>
        new ResendEmailSender(new HttpClient(handler) { BaseAddress = new Uri("https://api.resend.com/") },
            Options.Create(new EmailOptions { From = "Shop <no-reply@shop.vn>" }),
            Options.Create(new ResendOptions { ApiKey = apiKey }),
            NullLogger<ResendEmailSender>.Instance);

    [Fact]
    public async Task Sends_one_post_with_bearer_key_and_the_documented_json_fields()
    {
        var handler = new Handler(HttpStatusCode.OK, """{"id":"abc-123"}""");
        await Create(handler).SendAsync("khach@shop.vn", "Tiêu đề", "<p>Nội dung</p>");

        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("https://api.resend.com/emails", handler.Request.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.Request.Headers.Authorization!.Scheme);
        Assert.Equal("re_test_key", handler.Request.Headers.Authorization.Parameter);
        Assert.NotNull(handler.ContentLength);   // body buffer sẵn, không chunked

        using var json = JsonDocument.Parse(handler.RequestBody!);
        Assert.Equal("Shop <no-reply@shop.vn>", json.RootElement.GetProperty("from").GetString());
        Assert.Equal("khach@shop.vn", json.RootElement.GetProperty("to")[0].GetString());
        Assert.Equal("Tiêu đề", json.RootElement.GetProperty("subject").GetString());
        Assert.Equal("<p>Nội dung</p>", json.RootElement.GetProperty("html").GetString());
    }

    [Fact]
    public async Task Attachments_are_sent_base64_with_filename_and_omitted_when_none()
    {
        var handler = new Handler(HttpStatusCode.OK, """{"id":"abc-124"}""");
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D };
        await Create(handler).SendAsync("ncc@shop.vn", "Đơn đặt hàng", "<p>PO</p>", [new EmailAttachment("PO-1.pdf", "application/pdf", pdf)]);

        using var json = JsonDocument.Parse(handler.RequestBody!);
        var attachment = json.RootElement.GetProperty("attachments")[0];
        Assert.Equal("PO-1.pdf", attachment.GetProperty("filename").GetString());
        Assert.Equal(Convert.ToBase64String(pdf), attachment.GetProperty("content").GetString());

        var plain = new Handler(HttpStatusCode.OK, """{"id":"abc-125"}""");
        await Create(plain).SendAsync("a@b.vn", "s", "b");
        Assert.False(JsonDocument.Parse(plain.RequestBody!).RootElement.TryGetProperty("attachments", out _));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Create(plain).SendAsync("a@b.vn", "s", "b",
            [new EmailAttachment("../x.pdf", "application/pdf", pdf)]));   // tên tệp có đường dẫn
    }

    [Fact]
    public async Task Api_errors_and_missing_key_fail_loudly_instead_of_pretending_to_send()
    {
        var handler = new Handler(HttpStatusCode.Forbidden, """{"name":"validation_error","message":"The shop.vn domain is not verified."}""");
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => Create(handler).SendAsync("a@b.vn", "s", "b"));
        Assert.Equal(HttpStatusCode.Forbidden, error.StatusCode);
        Assert.Contains("not verified", error.Message);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Create(new Handler(HttpStatusCode.OK, "{}"), apiKey: null).SendAsync("a@b.vn", "s", "b"));
    }
}
