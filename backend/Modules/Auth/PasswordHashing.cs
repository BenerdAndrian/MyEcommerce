// Hash/verify mật khẩu (bcrypt). Giá trị không phải bcrypt hash (vd. marker "!" của user demo seed,
// dữ liệu cũ plain-text) = không đăng nhập được, không ném exception (trước đây BCrypt.Verify ném → 500).
public static class PasswordHashing
{
    // HasData của user demo dùng giá trị này: không có mật khẩu nào (kể cả hash) nằm trong migration
    public const string DisabledPasswordMarker = "!";

    public static string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password);

    public static bool Verify(string password, string? storedHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(storedHash))
            return false;

        try
        {
            return BCrypt.Net.BCrypt.Verify(password, storedHash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
