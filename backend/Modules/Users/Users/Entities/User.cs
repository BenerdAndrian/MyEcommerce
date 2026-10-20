using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace es
{
    [Table("User")]
    public class User : BaseEntity
    {
       
        [StringLength(100)]
        public string UserName{set;get;}= null!;
        [StringLength(100)]
        public string Email{set;get;}= null!;

        public string HashedPassword{set;get;}= null!;
        // Chưa có ảnh đại diện lúc đăng ký
        public string? AvatarUrl{set;get;}
        public int RoleID{set;get;}
        [ForeignKey("RoleID")]
        public virtual Role Role{set;get;} = null!;

        // Đổi khi đổi/đặt lại mật khẩu → JWT cũ (claim "sstamp") hết hiệu lực (SecurityStampValidator).
        // null = chưa từng đổi (token cũ không có claim vẫn hợp lệ).
        [StringLength(32)]
        public string? SecurityStamp{set;get;}
        // null = email chưa xác thực (chưa chặn tính năng nào; xem docs)
        public DateTime? EmailConfirmedAt{set;get;}
        // Email mới đang chờ xác nhận (luồng đổi email s15): chỉ thay Email khi chủ email mới bấm link
        [StringLength(100)]
        public string? PendingEmail{set;get;}
       
        public virtual ICollection<UserAddress> UserAddresses{set;get;} = new List<UserAddress>();
    }
}