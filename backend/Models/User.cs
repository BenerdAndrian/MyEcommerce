using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace es
{
    [Table("User")]
    public class User
    {
        [Key]
        public int UserID{set;get;}
        [StringLength(100)]
        public string UserName{set;get;}= null!;
        [StringLength(100)]
        public string Email{set;get;}= null!;

        public string HashedPassword{set;get;}= null!;
        public string AvatarUrl{set;get;} = null!;
        public int RoleID{set;get;} = 1;
        [ForeignKey("RoleID")]
        public virtual Role Role{set;get;} = null!;
       
        public virtual ICollection<UserAddress> UserAddresses{set;get;} = new List<UserAddress>();
        public virtual ICollection<PaymentStatus> PaymentStatus{set;get;} = new List<PaymentStatus>();
    }
}