using System.Text.RegularExpressions;

// P4 (design/procurement.md §8): mã vạch trên variant. Hai loại cùng một cột:
// - mã của hãng / GS1 (EAN-8, UPC-A, EAN-13, GTIN-14: toàn số, có số kiểm tra) — hàng mua lại dùng luôn mã trên bao bì;
// - mã nội bộ Code 128 (chữ + số) — hàng của shop, in từ SKU hoặc mã tự đặt.
// Một luật duy nhất cho chuẩn hóa / kiểm tra / sinh mã; mã quét → variant: VariantLookupService.ResolveAsync.
public static partial class BarcodeRules
{
    public const int MaxLength = 50;

    private static readonly int[] Gs1Lengths = [8, 12, 13, 14];

    [GeneratedRegex("^[A-Z0-9][A-Z0-9._-]{3,49}$")]
    private static partial Regex AllowedPattern();

    // Mã quét / nhập: bỏ khoảng trắng đầu cuối, chữ hoa (Code 128 nội bộ không phân biệt hoa thường)
    public static string? Normalize(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

    // Mã lưu trên variant; null = không có mã. Sai định dạng / sai số kiểm tra → BadRequest
    public static string? NormalizeForStorage(string? code)
    {
        var value = Normalize(code);
        if (value == null)
            return null;

        if (!AllowedPattern().IsMatch(value))
            throw new BadRequestException($"Mã vạch chỉ gồm chữ, số, '.', '_', '-' và dài 4–{MaxLength} ký tự.");

        if (value.All(char.IsAsciiDigit) && Gs1Lengths.Contains(value.Length) && !HasValidGs1CheckDigit(value))
            throw new BadRequestException("Mã vạch EAN/UPC sai số kiểm tra (chữ số cuối).");

        return value;
    }

    // GS1: từ phải sang trái (bỏ số kiểm tra) nhân 3,1,3,…; số kiểm tra = (10 − tổng mod 10) mod 10
    public static bool HasValidGs1CheckDigit(string digits)
    {
        var sum = 0;
        for (int i = digits.Length - 2, weight = 3; i >= 0; i--, weight = weight == 3 ? 1 : 3)
            sum += (digits[i] - '0') * weight;
        return (10 - sum % 10) % 10 == digits[^1] - '0';
    }

    // P4b: EAN-13 nội bộ = tiền tố GS1 "lưu hành hạn chế" 20–29 (không bao giờ trùng mã hãng) + 10 chữ số + số kiểm tra.
    // Phần số lấy từ Id variant → duy nhất theo cách dựng; attempt > 0 (mã đã bị ai đó nhập tay) → biến thể khác.
    public static string InternalEan13(string prefix, int variantId, int attempt = 0)
    {
        if (prefix is not { Length: 2 } || prefix[0] != '2' || !char.IsAsciiDigit(prefix[1]))
            throw new InvalidOperationException("Barcodes:InternalPrefix phải là 2 chữ số từ 20 đến 29 (GS1 dành cho mã nội bộ).");

        var body = (variantId + (long)attempt * 1_000_000_000L) % 10_000_000_000L;
        var digits = prefix + body.ToString("D10");
        var sum = 0;
        for (int i = digits.Length - 1, weight = 3; i >= 0; i--, weight = weight == 3 ? 1 : 3)
            sum += (digits[i] - '0') * weight;
        return digits + (10 - sum % 10) % 10;
    }
}

// Hạ tầng sinh mã nội bộ (P4b)
public class BarcodeOptions
{
    public const string SectionName = "Barcodes";

    // Variant tạo mới không có mã → tự sinh EAN-13 nội bộ
    public bool AutoGenerateInternal { get; set; } = true;
    public string InternalPrefix { get; set; } = "20";
}
