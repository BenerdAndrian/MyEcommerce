using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("PromotionVouchers")]
    public class PromotionVoucher
    {
        [Key]
        public int PromotionVoucherId { set; get; }
        public int PromotionId{set;get;}
        public virtual Promotion Promotion{set;get;}=null!;
        public string VoucherName{set;get;}=null!;
        public string VoucherCode{set;get;}=null!;
        public string Description{set;get;}=null!;
        public DateTime StartedAt{set;get;}
        public DateTime? EndedAt{set;get;}
        public TimeSpan? ValidTimeDays{set;get;}
        public DateTime CreatedAt{set;get;}
        public bool IsActive{set;get;} = true;
        public int UsedCount{set;get;}

        public ICollection<UserVoucher> UserVouchers = new List<UserVoucher>();
    }
}