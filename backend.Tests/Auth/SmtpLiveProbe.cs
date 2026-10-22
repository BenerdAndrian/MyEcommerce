using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Auth;

// GỬI 1 EMAIL THẬT qua SMTP trong user-secrets của backend (Gmail). Chỉ chạy khi SMTP_LIVE_TEST=1. Người nhận:
// SMTP_PROBE_TO, mặc định chính tài khoản Smtp:Username (tự gửi cho mình). Không in secret.
public class SmtpLiveProbe
{
    private const string BackendUserSecretsId = "b7415983-3d09-46fa-8b84-d39ac58c3a34";

    [Fact]
    public async Task Sends_one_real_email_through_the_configured_smtp_server()
    {
        if (Environment.GetEnvironmentVariable("SMTP_LIVE_TEST") != "1")
            return;

        var configuration = new ConfigurationBuilder().AddUserSecrets(BackendUserSecretsId).Build();
        var smtp = configuration.GetSection(SmtpOptions.SectionName).Get<SmtpOptions>() ?? new SmtpOptions();
        var email = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>() ?? new EmailOptions();
        Assert.False(string.IsNullOrWhiteSpace(smtp.Host), "Smtp:Host missing in user-secrets");

        var to = Environment.GetEnvironmentVariable("SMTP_PROBE_TO") ?? smtp.Username;
        Assert.False(string.IsNullOrWhiteSpace(to), "No recipient (SMTP_PROBE_TO / Smtp:Username)");

        IEmailSender sender = new SmtpEmailSender(Options.Create(email), Options.Create(smtp), NullLogger<SmtpEmailSender>.Instance);
        await sender.SendAsync(to!, "Kiểm tra email cửa hàng (SMTP)", "<p>Email thử từ backend: gửi qua SMTP thành công.</p>");
    }
}
