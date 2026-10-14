public interface ICurrentUserService
{
    public int UserId{get;}

    // Claim role đầu tiên. Một tài khoản có thể mang nhiều role (vai trò chính + UserRoles):
    // KHÔNG dùng để kiểm quyền, dùng IsInRole / Roles.
    public string Role{get;}

    // Mọi role trong token (rỗng khi chưa đăng nhập)
    public IReadOnlyCollection<string> Roles{get;}

    public bool IsInRole(string role);
}
