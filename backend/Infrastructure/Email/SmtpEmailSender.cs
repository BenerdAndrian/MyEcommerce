using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Options;

// Gửi email qua SMTP (System.Net.Mail, có sẵn trong .NET, không thêm package). User chọn s15 (2026-10-20): chưa có domain
// → Gmail SMTP để gửi được tới khách thật; cùng class dùng cho Mailpit (hộp thư thử local) hay SMTP của domain sau này.
// - Gmail: Host smtp.gmail.com, Port 587 (STARTTLS, EnableSsl = true), Username = địa chỉ Gmail, Password = App Password
//   (Google Account → Bảo mật → Xác minh 2 bước → Mật khẩu ứng dụng), chỉ ở user-secrets. Gmail ghi đè From khác tài khoản
//   → địa chỉ người gửi mặc định = Username (giữ tên hiển thị của Email:From). Giới hạn Gmail cá nhân ~500 người nhận/ngày.
// - Mailpit: Host localhost, Port 1025, EnableSsl = false, không Username.
// - Không retry tự động (giống Resend): lỗi → exception, AccountService log, khách bấm "gửi lại".
public class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string? Username { get; set; }
    public string? Password { get; set; }
    // Ghi đè địa chỉ người gửi; trống: Username nếu là email, không thì địa chỉ trong Email:From
    public string? FromAddress { get; set; }
    public int TimeoutSeconds { get; set; } = 15;
}

public sealed class SmtpEmailSender(IOptions<EmailOptions> emailOptions, IOptions<SmtpOptions> smtpOptions, ILogger<SmtpEmailSender> logger)
    : IEmailSender
{
    public async Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken = default)
    {
        var smtp = smtpOptions.Value;
        if (string.IsNullOrWhiteSpace(smtp.Host))
            throw new InvalidOperationException("Chưa cấu hình Smtp:Host.");
        EmailAttachment.EnsureWithinLimits(attachments);

        using var message = BuildMessage(ResolveFrom(emailOptions.Value.From, smtp), to, subject, htmlBody, attachments);
        // SmtpClient không thread-safe: mỗi email một client (email giao dịch ít, không cần pool)
        using var client = new SmtpClient(smtp.Host, smtp.Port) { EnableSsl = smtp.EnableSsl, DeliveryMethod = SmtpDeliveryMethod.Network };
        if (!string.IsNullOrWhiteSpace(smtp.Username))
            client.Credentials = new NetworkCredential(smtp.Username, smtp.Password);

        // SmtpClient.Timeout chỉ áp cho Send đồng bộ → timeout bằng token; hết giờ báo TimeoutException (không phải huỷ
        // của khách) để AccountService log và request đăng ký/quên mật khẩu vẫn trả về bình thường
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(smtp.TimeoutSeconds, 3, 60)));
        try
        {
            await client.SendMailAsync(message, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"SMTP {smtp.Host}:{smtp.Port} không phản hồi trong {smtp.TimeoutSeconds} giây.");
        }

        logger.LogInformation("Đã gửi email '{Subject}' qua SMTP {Host}.", subject, smtp.Host);
    }

    // Người gửi: Smtp:FromAddress > Username (nếu là email, bắt buộc với Gmail) > địa chỉ trong Email:From; tên hiển thị lấy từ Email:From
    public static MailAddress ResolveFrom(string configuredFrom, SmtpOptions smtp)
    {
        var configured = new MailAddress(configuredFrom);
        var address = !string.IsNullOrWhiteSpace(smtp.FromAddress) ? smtp.FromAddress
            : MailAddress.TryCreate(smtp.Username, out var login) ? login.Address
            : configured.Address;
        return new MailAddress(address, configured.DisplayName, Encoding.UTF8);
    }

    public static MailMessage BuildMessage(MailAddress from, string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null)
    {
        var message = new MailMessage
        {
            From = from,
            Subject = subject,
            Body = htmlBody,
            IsBodyHtml = true,
            // Tiếng Việt có dấu
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            HeadersEncoding = Encoding.UTF8
        };
        message.To.Add(new MailAddress(to));
        // MailMessage.Dispose giải phóng luôn stream của Attachment
        foreach (var file in attachments ?? [])
            message.Attachments.Add(new Attachment(new MemoryStream(file.Content), file.FileName, file.ContentType));
        return message;
    }
}
