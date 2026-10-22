// Ghi lại email thay vì gửi (AppHarness); test đọc link/token từ nội dung
public sealed class RecordingEmailSender : IEmailSender
{
    public List<(string To, string Subject, string Body)> Sent { get; } = [];

    // Giả lập nhà cung cấp email lỗi ở lần gửi kế tiếp
    public bool FailNext { get; set; }

    // Tệp đính kèm theo cùng thứ tự với Sent
    public List<IReadOnlyList<EmailAttachment>> Attachments { get; } = [];

    public Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment> attachments, CancellationToken cancellationToken = default)
    {
        if (FailNext)
        {
            FailNext = false;
            throw new InvalidOperationException("smtp down (test)");
        }
        EmailAttachment.EnsureWithinLimits(attachments);
        lock (Sent)
        {
            Sent.Add((to, subject, htmlBody));
            Attachments.Add(attachments);
        }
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
