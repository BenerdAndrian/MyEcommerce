using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("UserVouchers")]
    public class UserVoucher
    {
        [Key]
        public int UserVoucherId { set; get; }
        public int PromotionVoucherId{set;get;}
        public virtual PromotionVoucher PromotionVoucher{set;get;}=null!;
        public int UserId{set;get;}
        public virtual User User{set;get;}=null!;
        public DateTime IssuedAt{set;get;}
        public DateTime? ExpiredAt{set;get;}
        public TimeSpan? ValidationTimeDays{set;get;}
        public DateTime? UsedAt{set;get;}
        public bool IsUsed{set;get;} = false;


    }
}