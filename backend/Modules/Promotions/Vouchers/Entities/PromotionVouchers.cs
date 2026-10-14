using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("PromotionVouchers")]
    public class PromotionVoucher : BaseEntity
    {
       
        public int PromotionId{set;get;}
        public virtual Promotion Promotion{set;get;}=null!;
        public string VoucherName{set;get;}=null!;
        public string VoucherCode{set;get;}=null!;
        public string Description{set;get;}=null!;
        public DateTime StartedAt{set;get;}
        public DateTime? EndedAt{set;get;}
        public TimeSpan? ValidTimeDays{set;get;}
        public bool IsActive{set;get;} = true;
        public int UsedCount{set;get;}
        public int ReserveQuantity{set;get;}
        public int UsageLimit{set;get;}
        public ICollection<UserVoucher> UserVouchers { get; set; } = new List<UserVoucher>();
    }
}