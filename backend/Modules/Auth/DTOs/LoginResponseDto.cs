public class LoginResponseDto
{
    public string AccessToken { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public string TokenType { get; set; } = "Bearer";

    // Gia hạn phiên (POST api/Auth/refresh): dùng một lần, mỗi lần đổi được cặp token mới
    public string RefreshToken { get; set; } = string.Empty;

    public DateTime RefreshExpiresAt { get; set; }

    // s15u: true = lần đăng nhập này vừa hủy yêu cầu xóa tài khoản đang chờ (FE báo cho khách)
    public bool DeletionRequestCancelled { get; set; }
}

public class RefreshSessionRequestDto
{
    public string RefreshToken { get; set; } = string.Empty;
}
