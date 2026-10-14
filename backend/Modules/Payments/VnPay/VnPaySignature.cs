using System.Net;
using System.Security.Cryptography;
using System.Text;

// Ký/kiểm chữ ký VNPay: các tham số vnp_* (bỏ giá trị rỗng) sắp xếp theo key
// (ordinal), URL-encode key và value, nối bằng '&', HMAC-SHA512 với HashSecret.
public static class VnPaySignature
{
    public const string SecureHashKey = "vnp_SecureHash";
    public const string SecureHashTypeKey = "vnp_SecureHashType";

    public static string BuildQuery(IEnumerable<KeyValuePair<string, string>> parameters)
    {
        return string.Join("&", parameters
            .Where(x => !string.IsNullOrEmpty(x.Value))
            .OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => WebUtility.UrlEncode(x.Key) + "=" + WebUtility.UrlEncode(x.Value)));
    }

    public static string Sign(string data, string hashSecret)
    {
        var hash = HMACSHA512.HashData(
            Encoding.UTF8.GetBytes(hashSecret),
            Encoding.UTF8.GetBytes(data));

        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    // Kiểm chữ ký các tham số VNPay gửi về (IPN/return)
    public static bool Verify(
        IEnumerable<KeyValuePair<string, string>> parameters,
        string hashSecret)
    {
        var list = parameters.ToList();

        var received = list
            .FirstOrDefault(x => x.Key == SecureHashKey)
            .Value;

        if (string.IsNullOrWhiteSpace(received))
            return false;

        var data = BuildQuery(list.Where(x =>
            x.Key.StartsWith("vnp_", StringComparison.Ordinal) &&
            x.Key != SecureHashKey &&
            x.Key != SecureHashTypeKey));

        var expected = Sign(data, hashSecret);

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(received.ToLowerInvariant()));
    }
}
