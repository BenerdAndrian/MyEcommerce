using System.Text.RegularExpressions;

// Số điện thoại của khách (T1, POS 2026-10-27): một luật cho quầy (tra / tạo tài khoản), đơn tại quầy và hồ sơ khách.
// Dạng chuẩn để so trùng: số VN viết +84… / 84… đưa về 0…; số nước ngoài giữ +mã nước.
public static partial class PhoneNumberRules
{
    public const int MaxLength = 20;

    [GeneratedRegex(@"^\+?[0-9]{8,15}$")]
    private static partial Regex Pattern();

    // null = bỏ trống; sai định dạng → 400
    public static string? Normalize(string? phone)
    {
        var compact = phone == null ? "" : Regex.Replace(phone, @"[\s.\-()]", "");
        if (compact.Length == 0)
            return null;
        if (!Pattern().IsMatch(compact))
            throw new BadRequestException("Số điện thoại không hợp lệ.");
        if (compact.StartsWith("+84"))
            return "0" + compact[3..];
        if (compact.StartsWith("84") && compact.Length == 11)
            return "0" + compact[2..];
        return compact;
    }
}
