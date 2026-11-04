using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Castle.Components.DictionaryAdapter;
using es;

public class UserResponseDto
{
        public int UserID { get; set; }

        public string UserName { get; set; } = string.Empty;

        // null = tài khoản tạo tại quầy chỉ bằng SĐT (T1)
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        // null = SĐT chưa xác minh bằng OTP (vd. nhân viên nhập tại quầy)
        public DateTime? PhoneVerifiedAt { get; set; }
        public string? FullName { get; set; }
 
        public int RoleID { get; set; }

        public string RoleName{set;get;} = null!;

        // Mọi role hiệu lực (s12 nhiều role / tài khoản) + ngày tạo cho màn danh sách
        public List<string> Roles{set;get;} = new();
        public string? AvatarUrl{set;get;}
        public DateTime CreatedAt{set;get;}
        public DateTime? EmailConfirmedAt{set;get;}
        // s15c: khóa (Admin) / đã đóng tài khoản
        public DateTime? LockedAt{set;get;}
        public string? LockReason{set;get;}
        public DateTime? DeletedAt{set;get;}
        // s15u: khách đã yêu cầu xóa tài khoản (null = không có yêu cầu đang chờ)
        public DateTime? DeletionRequestedAt{set;get;}
        public DateTime? DeletionScheduledAt{set;get;}
        public string? DeletionReason{set;get;}

}