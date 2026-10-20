// GET api/User (Admin): lọc + phân trang. Search: tên đăng nhập hoặc email. Role: tên role hiệu lực
// (UserRoles ∪ role chính), vd. "Warehouse". SortBy: id (mặc định, mới nhất trước) | username.
// Status (s15c): active (mặc định: chưa khóa, chưa đóng) | locked | deleted | all
public class UserQueryDto : BaseQueryDto
{
    public string? Role { get; set; }
    public string? Status { get; set; }
}
