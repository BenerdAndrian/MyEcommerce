// Ghi lại email thay vì gửi (AppHarness); test đọc link/token từ nội dung
public sealed class RecordingEmailSender : IEmailSender
{
    public List<(string To, string Subject, string Body)> Sent { get; } = [];

    public Task SendAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        lock (Sent)
            Sent.Add((to, subject, htmlBody));
        return Task.CompletedTask;
    }

    // token=... trong link của email gần nhất gửi tới địa chỉ này
    public string LastToken(string to)
    {
        var body = Sent.Last(x => x.To == to).Body;
        var start = body.IndexOf("token=", StringComparison.Ordinal) + "token=".Length;
        var end = body.IndexOfAny(['"', '<', '&'], start);
        return Uri.UnescapeDataString(body[start..end]);
    }
}
