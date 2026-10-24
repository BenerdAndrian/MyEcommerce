public class LoginResponseDto
{
    public string AccessToken { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public string TokenType { get; set; } = "Bearer";

    // s15u: true = lần đăng nhập này vừa hủy yêu cầu xóa tài khoản đang chờ (FE báo cho khách)
    public bool DeletionRequestCancelled { get; set; }
}