// Tên hiển thị của khách (User.FullName): một luật cho mọi nơi đặt tên (khách tự sửa online, nhân viên đăng ký tại quầy).
public static class CustomerNameRules
{
    public const int MaxLength = 100;

    // Bỏ khoảng trắng thừa; rỗng = không có tên (hiển thị tên đăng nhập); quá dài → 400
    public static string? Normalize(string? name)
    {
        var trimmed = string.Join(' ', (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (trimmed.Length == 0)
            return null;
        if (trimmed.Length > MaxLength)
            throw new BadRequestException($"Tên tối đa {MaxLength} ký tự.");
        return trimmed;
    }
}
