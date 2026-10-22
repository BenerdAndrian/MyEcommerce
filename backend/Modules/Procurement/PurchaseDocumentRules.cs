using System.Text;

// Cấu hình hạ tầng của kho chứng từ (không phải giá trị kinh doanh)
public class PurchaseDocumentOptions
{
    public const string SectionName = "PurchaseDocuments";

    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;
    // Link tải sống ngắn: lộ link (log, chia sẻ nhầm) chỉ dùng được vài phút
    public int DownloadLinkMinutes { get; set; } = 5;
    public string Folder { get; set; } = "purchase-documents";
}

// Luật thuần cho file chứng từ: loại file được nhận và kiểm "chữ ký" đầu file (không tin Content-Type / đuôi do client gửi).
public static class PurchaseDocumentRules
{
    private sealed record FileKind(string Format, string[] Extensions, string[] ContentTypes);

    private static readonly FileKind Pdf = new("pdf", [".pdf"], ["application/pdf"]);
    private static readonly FileKind Png = new("png", [".png"], ["image/png"]);
    private static readonly FileKind Jpeg = new("jpg", [".jpg", ".jpeg"], ["image/jpeg"]);
    // Hóa đơn điện tử VN là XML
    private static readonly FileKind Xml = new("xml", [".xml"], ["application/xml", "text/xml"]);

    public const int HeaderBytes = 16;

    // Trả về format lưu trữ ("pdf", "png", "jpg", "xml"); sai loại / nội dung không khớp → BadRequest
    public static string ValidateFile(string fileName, string? contentType, long size, ReadOnlySpan<byte> header, long maxSize)
    {
        if (size <= 0)
            throw new BadRequestException("File rỗng.");
        if (size > maxSize)
            throw new BadRequestException($"File vượt quá {maxSize / (1024 * 1024)} MB.");

        var extension = Path.GetExtension(fileName ?? "").ToLowerInvariant();
        var kind = new[] { Pdf, Png, Jpeg, Xml }.FirstOrDefault(x => x.Extensions.Contains(extension))
            ?? throw new BadRequestException("Chỉ nhận chứng từ PDF, XML, PNG hoặc JPEG.");

        if (string.IsNullOrWhiteSpace(contentType) || !kind.ContentTypes.Contains(contentType.Trim().ToLowerInvariant()))
            throw new BadRequestException($"Loại file '{contentType}' không khớp đuôi {extension}.");

        if (Detect(header) != kind.Format)
            throw new BadRequestException("Nội dung file không đúng định dạng khai báo.");

        return kind.Format;
    }

    private static string? Detect(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith("%PDF-"u8))
            return "pdf";
        if (header.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            return "png";
        if (header.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
            return "jpg";

        // XML: BOM UTF-8 tùy chọn, khoảng trắng, rồi '<'
        var rest = header.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? header[3..] : header;
        var text = Encoding.ASCII.GetString(rest).TrimStart();
        return text.StartsWith('<') ? "xml" : null;
    }

    // Tên file người dùng tải về: bỏ ký tự đường dẫn / điều khiển, giới hạn độ dài
    public static string SafeFileName(string fileName)
    {
        var name = Path.GetFileName(fileName ?? "").Trim();
        var cleaned = new string(name.Where(c => !char.IsControl(c) && !Path.GetInvalidFileNameChars().Contains(c) && c != '"').ToArray());
        if (string.IsNullOrWhiteSpace(cleaned))
            cleaned = "document";
        return cleaned.Length <= 200 ? cleaned : cleaned[^200..];
    }

    public static string? NormalizeNumber(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    public static string NormalizeSeries(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : value.Trim().ToUpperInvariant();
}
