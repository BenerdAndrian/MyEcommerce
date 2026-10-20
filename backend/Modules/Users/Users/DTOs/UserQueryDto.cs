// GET api/User (Admin): lọc + phân trang. Search: tên đăng nhập hoặc email. Role: tên role hiệu lực
// (UserRoles ∪ role chính), vd. "Warehouse". SortBy: id (mặc định, mới nhất trước) | username.
public class UserQueryDto : BaseQueryDto
{
    public string? Role { get; set; }
}
