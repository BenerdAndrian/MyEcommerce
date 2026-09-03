using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("PromotionCoupons")]
    public class PromotionCoupon
    {
        [Key]
        public int PromotionCouponId { set; get; }
        public int PromotionId{set;get;}
        public virtual Promotion Promotion{set;get;}=null!;
        public string Code{set;get;} = null!;
        public int? UsageLimit{set;get;}
        public int UsedCount{set;get;}=0;
        public string Description{set;get;}=null!;
        public DateTime StartedAt{set;get;}
        public DateTime? EndedAt{set;get;}
        public DateTime CreatedAt{set;get;}
        public DateTime? UpdatedAt{set;get;}

        public bool IsActive{set;get;} = true;


    }
}