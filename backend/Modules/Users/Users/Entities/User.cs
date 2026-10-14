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
       
        public virtual ICollection<UserAddress> UserAddresses{set;get;} = new List<UserAddress>();
    }
}