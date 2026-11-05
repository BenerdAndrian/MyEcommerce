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
        // null = tài khoản khách tạo tại quầy chỉ bằng SĐT (T1, POS); mọi email gửi đi bỏ qua tài khoản không có email
        [StringLength(100)]
        public string? Email{set;get;}
        // T1 (POS): SĐT khách, dạng chuẩn PhoneNumberRules (duy nhất); tên hiển thị không bắt buộc
        [StringLength(PhoneNumberRules.MaxLength)]
        public string? PhoneNumber{set;get;}
        // s15v T2/T3: SĐT đã xác minh bằng OTP (đăng nhập SĐT, khách xác nhận đặt hộ); null = chỉ đọc miệng tại quầy
        public DateTime? PhoneVerifiedAt{set;get;}
        [StringLength(100)]
        public string? FullName{set;get;}

        public string HashedPassword{set;get;}= null!;
        // Chưa có ảnh đại diện lúc đăng ký; tự đổi / gỡ qua IUserAvatarService
        public string? AvatarUrl{set;get;}
        // PublicId trên Cloudinary để xóa ảnh cũ qua outbox khi thay / gỡ / đóng tài khoản (2026-11-05)
        [StringLength(255)]
        public string? AvatarPublicId{set;get;}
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

        // Khóa tài khoản (Admin, s15c): không đăng nhập được, JWT cũ bị từ chối; LockReason hiển thị cho chủ tài khoản
        public DateTime? LockedAt{set;get;}
        [StringLength(AccountStatusRules.MaxLockReasonLength)]
        public string? LockReason{set;get;}
        public int? LockedByUserId{set;get;}
        // Đóng tài khoản (s15c): dữ liệu cá nhân đã ẩn danh, đơn/thanh toán giữ lại cho kế toán; không bao giờ mở lại
        public DateTime? DeletedAt{set;get;}

        // Yêu cầu xóa tài khoản của khách (s15u): đóng tự động khi tới DeletionScheduledAt (snapshot thời gian chờ lúc
        // yêu cầu) nếu không còn việc dở; đăng nhập lại = hủy yêu cầu (AccountDeletionService)
        public DateTime? DeletionRequestedAt{set;get;}
        public DateTime? DeletionScheduledAt{set;get;}
        [StringLength(AccountDeletionRules.MaxReasonLength)]
        public string? DeletionReason{set;get;}
        // Đã báo khách "chưa xóa được vì còn việc dở" (báo một lần cho mỗi yêu cầu)
        public DateTime? DeletionBlockedNotifiedAt{set;get;}
        // Đã gửi email nhắc "sắp xóa" (s15v, một lần cho mỗi yêu cầu)
        public DateTime? DeletionReminderSentAt{set;get;}
       
        public virtual ICollection<UserAddress> UserAddresses{set;get;} = new List<UserAddress>();
    }
}