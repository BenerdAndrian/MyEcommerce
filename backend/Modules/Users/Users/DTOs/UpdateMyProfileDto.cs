// Khách tự sửa hồ sơ (PATCH api/User/me). Email đổi qua api/Auth/change-email, SĐT qua api/Auth/phone/link (OTP),
// tên đăng nhập cố định.
public class UpdateMyProfileDto
{
    public string? FullName { get; set; }
}
