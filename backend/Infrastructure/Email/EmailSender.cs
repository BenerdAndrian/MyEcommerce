// Gửi email giao dịch (đặt lại mật khẩu, xác thực, đổi email, thông báo bảo mật). Nhà cung cấp: SmtpEmailSender (Gmail khi
// chưa có domain, user chọn s15), ResendEmailSender (khi có domain đã xác minh), LogEmailSender (chưa cấu hình, dev/test).
// Thêm nhà cung cấp = 1 class IEmailSender + 1 giá trị EmailProvider + DI.
public interface IEmailSender
{
    // Nhà cung cấp chỉ cài 1 hàm (có đính kèm); email không đính kèm đi qua đây với danh sách rỗng
    Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken = default);

    Task SendAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default) =>
        SendAsync(to, subject, htmlBody, [], cancellationToken);
}

public static class EmailSenderExtensions
{
    // Email giao dịch gửi SAU khi dữ liệu đã lưu: lỗi gửi chỉ log (không log nội dung — có thể chứa token), luồng
    // nghiệp vụ không hỏng; khách yêu cầu gửi lại được. Hủy request (OperationCanceledException) vẫn ném ra.
    // Tài khoản không có email (tạo tại quầy bằng SĐT, T1) → không gửi, không lỗi
    public static async Task SendSafelyAsync(this IEmailSender sender, ILogger logger, string? to, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(to))
            return;
        try
        {
            await sender.SendAsync(to, subject, htmlBody, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Gửi email '{Subject}' thất bại.", subject);
        }
    }
}

public class EmailOptions
{
    public const string SectionName = "Email";

    // Gốc URL frontend để dựng link trong email, vd. https://shop.example.com
    public string FrontendBaseUrl { get; set; } = "http://localhost:5173";
    // Người gửi; phải thuộc domain đã xác minh ở nhà cung cấp (Resend)
    public string From { get; set; } = "Shop <onboarding@resend.dev>";
    // "Smtp" | "Resend" | "Log". Trống: tự chọn, xem EmailProviderSelection
    public string? Provider { get; set; }
    public int PasswordResetMinutes { get; set; } = 30;
    public int EmailVerificationHours { get; set; } = 24;
}

public sealed class LogEmailSender(ILogger<LogEmailSender> logger, IHostEnvironment environment) : IEmailSender
{
    public Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken = default)
    {
        EmailAttachment.EnsureWithinLimits(attachments);
        // Nội dung chứa token một lần: chỉ ghi ở Development (để thử luồng); môi trường khác chỉ ghi người nhận + tiêu đề
        if (environment.IsDevelopment())
            logger.LogInformation("Email (dev, không gửi thật) tới {To}: {Subject} [đính kèm: {Attachments}]\n{Body}", to, subject,
                string.Join(", ", attachments.Select(x => $"{x.FileName} {x.Content.Length} B")), htmlBody);
        else
            logger.LogWarning("Chưa cấu hình nhà cung cấp email: email tới {To} ({Subject}) không được gửi.", to, subject);

        return Task.CompletedTask;
    }
}

public enum EmailProvider { Log, Smtp, Resend }

// Chọn nhà cung cấp email lúc khởi động (quy tắc thuần, test được). Ghi rõ Email:Provider mà thiếu cấu hình của nó →
// dừng khởi động (fail closed), không âm thầm chuyển sang Log khiến khách không nhận được email.
public static class EmailProviderSelection
{
    public static EmailProvider Resolve(string? provider, bool hasSmtpHost, bool hasResendKey)
    {
        if (string.IsNullOrWhiteSpace(provider))
            // Smtp trước: cấu hình Smtp:Host là chủ ý chọn SMTP dù vẫn còn Resend:ApiKey cũ trong user-secrets
            return hasSmtpHost ? EmailProvider.Smtp : hasResendKey ? EmailProvider.Resend : EmailProvider.Log;

        if (!Enum.TryParse<EmailProvider>(provider, ignoreCase: true, out var chosen) || !Enum.IsDefined(chosen))
            throw new InvalidOperationException($"Email:Provider '{provider}' không hợp lệ (Smtp | Resend | Log).");
        if (chosen == EmailProvider.Smtp && !hasSmtpHost)
            throw new InvalidOperationException("Email:Provider = Smtp nhưng thiếu Smtp:Host.");
        if (chosen == EmailProvider.Resend && !hasResendKey)
            throw new InvalidOperationException("Email:Provider = Resend nhưng thiếu Resend:ApiKey.");
        return chosen;
    }
}
