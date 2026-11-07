// Một chỗ kiểm file ảnh khách gửi (chat, ảnh minh chứng đổi / trả): Content-Type phải khớp chữ ký đầu file,
// không tin đuôi / loại do client khai. Trả về định dạng để lưu (png / jpg / gif / webp).
public static class ImageContentRules
{
    // Số byte đầu file cần đọc để nhận chữ ký
    public const int HeaderLength = 12;

    public static string Format(string? contentType, ReadOnlySpan<byte> bytes)
    {
        var type = contentType?.ToLowerInvariant();
        if (type == "image/png" && bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "png";
        if (type == "image/jpeg" && bytes.StartsWith(new byte[] { 255, 216, 255 })) return "jpg";
        if (type == "image/gif" && (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8))) return "gif";
        if (type == "image/webp" && bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8)) return "webp";
        throw new BadRequestException("Chỉ nhận ảnh PNG, JPEG, GIF hoặc WebP có nội dung đúng định dạng.");
    }
}
