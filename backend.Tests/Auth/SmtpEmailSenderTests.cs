using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Auth;

// SMTP (s15, Gmail khi chưa có domain): gửi qua máy chủ SMTP giả trong tiến trình (đúng giao thức, không mạng ngoài);
// người gửi theo tài khoản đăng nhập; lỗi/timeout → exception để AccountService log; quy tắc chọn nhà cung cấp fail closed.
public class SmtpEmailSenderTests
{
    // Máy chủ SMTP tối thiểu: 1 phiên, trả lời EHLO/MAIL/RCPT/DATA/QUIT, ghi lại lệnh + nội dung DATA
    private sealed class FakeSmtpServer : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        public List<string> Commands { get; } = [];
        public string Data { get; private set; } = "";
        public Task Session { get; }

        public FakeSmtpServer(string rcptReply = "250 OK", bool silent = false)
        {
            listener.Start();
            Session = Task.Run(async () =>
            {
                using var client = await listener.AcceptTcpClientAsync();
                if (silent) { await Task.Delay(TimeSpan.FromSeconds(10)); return; }
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
                await writer.WriteLineAsync("220 fake ESMTP");
                while (await reader.ReadLineAsync() is { } line)
                {
                    Commands.Add(line);
                    var verb = line.Split(' ')[0].ToUpperInvariant();
                    if (verb is "EHLO" or "HELO") await writer.WriteLineAsync("250 fake");
                    else if (verb == "RCPT") await writer.WriteLineAsync(rcptReply);
                    else if (verb == "DATA")
                    {
                        await writer.WriteLineAsync("354 go");
                        var data = new StringBuilder();
                        while (await reader.ReadLineAsync() is { } body && body != ".") data.AppendLine(body);
                        Data = data.ToString();
                        await writer.WriteLineAsync("250 queued");
                    }
                    else if (verb == "QUIT") { await writer.WriteLineAsync("221 bye"); break; }
                    else await writer.WriteLineAsync("250 OK");
                }
            });
        }

        public void Dispose() => listener.Stop();
    }

    private static IEmailSender Create(int port, string? username = null, int timeoutSeconds = 15) =>
        new SmtpEmailSender(Options.Create(new EmailOptions { From = "Cửa hàng <onboarding@resend.dev>" }),
            Options.Create(new SmtpOptions { Host = "127.0.0.1", Port = port, EnableSsl = false, Username = username, TimeoutSeconds = timeoutSeconds }),
            NullLogger<SmtpEmailSender>.Instance);

    [Fact]
    public async Task Sends_html_mail_over_smtp_to_the_customer()
    {
        using var server = new FakeSmtpServer();
        await Create(server.Port).SendAsync("khach@example.com", "Đặt lại mật khẩu", "<p>Mã: abc</p>");
        await server.Session.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Contains(server.Commands, c => c.StartsWith("MAIL FROM:<onboarding@resend.dev>", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(server.Commands, c => c.StartsWith("RCPT TO:<khach@example.com>", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("text/html", server.Data);
        Assert.Contains("charset=utf-8", server.Data, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Attachment_is_sent_as_a_mime_part()
    {
        using var server = new FakeSmtpServer();
        var pdf = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 test");
        await Create(server.Port).SendAsync("ncc@example.com", "Đơn đặt hàng PO-1", "<p>PO</p>", [new EmailAttachment("PO-1.pdf", "application/pdf", pdf)]);
        await server.Session.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Contains("multipart/mixed", server.Data);
        Assert.Contains("application/pdf", server.Data);
        Assert.Contains("PO-1.pdf", server.Data);
        Assert.Contains(Convert.ToBase64String(pdf), server.Data.Replace("\r", "").Replace("\n", ""));
    }

    [Fact]
    public void Sender_address_follows_the_smtp_login_so_gmail_does_not_rewrite_it()
    {
        var from = SmtpEmailSender.ResolveFrom("Cửa hàng <onboarding@resend.dev>", new SmtpOptions { Username = "shop.owner@gmail.com" });
        Assert.Equal("shop.owner@gmail.com", from.Address);
        Assert.Equal("Cửa hàng", from.DisplayName);

        var overridden = SmtpEmailSender.ResolveFrom("Shop <a@b.vn>", new SmtpOptions { Username = "login", FromAddress = "no-reply@b.vn" });
        Assert.Equal("no-reply@b.vn", overridden.Address);
        Assert.Equal("a@b.vn", SmtpEmailSender.ResolveFrom("Shop <a@b.vn>", new SmtpOptions { Username = "login-not-email" }).Address);
    }

    [Fact]
    public async Task Rejected_recipient_and_silent_server_fail_loudly()
    {
        using (var server = new FakeSmtpServer(rcptReply: "550 mailbox unavailable"))
            await Assert.ThrowsAnyAsync<Exception>(() => Create(server.Port).SendAsync("x@example.com", "s", "b"));

        using var silent = new FakeSmtpServer(silent: true);
        await Assert.ThrowsAsync<TimeoutException>(() => Create(silent.Port, timeoutSeconds: 3).SendAsync("x@example.com", "s", "b"));

        IEmailSender missingHost = new SmtpEmailSender(Options.Create(new EmailOptions()), Options.Create(new SmtpOptions()), NullLogger<SmtpEmailSender>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(() => missingHost.SendAsync("x@example.com", "s", "b"));
    }

    [Theory]
    [InlineData(null, true, true, EmailProvider.Smtp)]
    [InlineData("", false, true, EmailProvider.Resend)]
    [InlineData(null, false, false, EmailProvider.Log)]
    [InlineData("resend", true, true, EmailProvider.Resend)]
    [InlineData("Log", true, true, EmailProvider.Log)]
    public void Provider_selection(string? provider, bool hasSmtpHost, bool hasResendKey, EmailProvider expected) =>
        Assert.Equal(expected, EmailProviderSelection.Resolve(provider, hasSmtpHost, hasResendKey));

    [Theory]
    [InlineData("Smtp", false, true)]
    [InlineData("Resend", true, false)]
    [InlineData("Gmail", true, true)]
    [InlineData("5", true, true)]
    public void Explicit_provider_without_its_configuration_stops_startup(string provider, bool hasSmtpHost, bool hasResendKey) =>
        Assert.Throws<InvalidOperationException>(() => EmailProviderSelection.Resolve(provider, hasSmtpHost, hasResendKey));
}
