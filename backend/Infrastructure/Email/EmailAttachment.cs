// Tệp đính kèm email (P5: PDF đơn đặt hàng gửi đối tác). Giữ nhỏ: email giao dịch, không phải kho tệp.
public sealed record EmailAttachment(string FileName, string ContentType, byte[] Content)
{
    // Giới hạn chung an toàn cho mọi nhà cung cấp (Gmail 25 MB / thư, Resend 40 MB sau base64)
    public const int MaxTotalBytes = 10 * 1024 * 1024;

    public static void EnsureWithinLimits(IReadOnlyList<EmailAttachment> attachments)
    {
        if (attachments.Sum(x => (long)x.Content.Length) > MaxTotalBytes)
            throw new InvalidOperationException($"Tệp đính kèm vượt {MaxTotalBytes / (1024 * 1024)} MB.");
        if (attachments.Any(x => string.IsNullOrWhiteSpace(x.FileName) || x.FileName.IndexOfAny(['/', '\\', '\r', '\n', '"']) >= 0))
            throw new InvalidOperationException("Tên tệp đính kèm không hợp lệ.");
    }
}
