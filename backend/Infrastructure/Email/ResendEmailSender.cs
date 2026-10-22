using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

// Gửi email qua Resend (https://resend.com/docs/api-reference/emails/send-email, đọc 2026-10-20):
// POST https://api.resend.com/emails, header Authorization: Bearer <Resend:ApiKey>, body { from, to[], subject, html, attachments? }.
// - API key chỉ ở user-secrets / secret manager (Resend:ApiKey), không log.
// - From phải thuộc domain đã xác minh trong Resend. Chưa có domain: "onboarding@resend.dev" chỉ gửi được tới email
//   chủ tài khoản Resend (đủ để thử ở dev); production cần domain riêng + SPF/DKIM/DMARC.
// - Không retry tự động: email đặt lại mật khẩu/xác thực gửi trùng gây rối; lỗi → exception, AccountService log,
//   khách bấm "gửi lại". Timeout ngắn để request đăng ký/quên mật khẩu không bị treo.
public class ResendOptions
{
    public const string SectionName = "Resend";

    public string? ApiKey { get; set; }
    public string BaseUrl { get; set; } = "https://api.resend.com/";
    public int TimeoutSeconds { get; set; } = 10;
}

public sealed class ResendEmailSender(HttpClient http, IOptions<EmailOptions> emailOptions, IOptions<ResendOptions> resendOptions, ILogger<ResendEmailSender> logger)
    : IEmailSender
{
    public async Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken = default)
    {
        var apiKey = resendOptions.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Chưa cấu hình Resend:ApiKey.");
        EmailAttachment.EnsureWithinLimits(attachments);

        using var request = new HttpRequestMessage(HttpMethod.Post, "emails")
        {
            Content = JsonContent.Create(new ResendSendRequest(emailOptions.Value.From, [to], subject, htmlBody,
                attachments.Count == 0 ? null : attachments.Select(x => new ResendAttachment(x.FileName, Convert.ToBase64String(x.Content))).ToArray()))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        // Body JSON buffer sẵn (Content-Length), giống adapter EasyPost/GHN
        await request.Content.LoadIntoBufferAsync(cancellationToken);

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // Lỗi Resend trả JSON { name, message } — không chứa key/nội dung email, log được để chẩn đoán (vd. domain chưa xác minh)
            var error = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Resend trả {(int)response.StatusCode}: {Truncate(error, 300)}", null, response.StatusCode);
        }

        var sent = await response.Content.ReadFromJsonAsync<ResendSendResponse>(cancellationToken);
        logger.LogInformation("Đã gửi email '{Subject}' qua Resend (id {EmailId}).", subject, sent?.Id);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private sealed record ResendSendRequest(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] string[] To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("html")] string Html,
        // Tài liệu Resend: attachments[{ filename, content (base64) }]; null → bỏ khỏi JSON
        [property: JsonPropertyName("attachments"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ResendAttachment[]? Attachments);

    private sealed record ResendAttachment(
        [property: JsonPropertyName("filename")] string FileName,
        [property: JsonPropertyName("content")] string Content);

    private sealed record ResendSendResponse([property: JsonPropertyName("id")] string? Id);
}
