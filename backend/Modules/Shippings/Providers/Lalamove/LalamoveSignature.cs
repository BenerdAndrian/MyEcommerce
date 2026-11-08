using System.Security.Cryptography;
using System.Text;

// ⚙️ Chữ ký HMAC-SHA256 của Lalamove v3, dùng chung cho request gửi đi và webhook nhận về (đã đối chiếu mẫu trong tài liệu webhook):
//   raw = "{timestamp}\r\n{METHOD}\r\n{path}\r\n\r\n{body}", khóa = ApiSecret, kết quả hex chữ thường.
// Request: timestamp mili-giây, header "Authorization: hmac {ApiKey}:{timestamp}:{signature}".
// Webhook: timestamp giây (trường "timestamp" trong body), method POST, path của URL webhook, body = JSON gọn của trường "data".
public static class LalamoveSignature
{
    public static string Sign(string secret, long timestamp, string method, string path, string body)
    {
        var raw = $"{timestamp}\r\n{method}\r\n{path}\r\n\r\n{body}";
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string AuthorizationHeader(string apiKey, long timestamp, string signature) =>
        $"hmac {apiKey}:{timestamp}:{signature}";

    // So sánh constant-time (không lộ độ dài khớp qua thời gian phản hồi)
    public static bool Matches(string expected, string? provided) =>
        !string.IsNullOrEmpty(provided) &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(provided.ToLowerInvariant()));
}
