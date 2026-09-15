using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("OrderPromotions")]
    public class OrderPromotion : Entity
    {
       
        public int OrderId{set;get;}
        public virtual Order Order{set;get;} = null!;
        public int PromotionId{set;get;}
        public virtual Promotion Promotion{set;get;}=null!;
        public int PromotionNameSnapshot{set;get;}
        public int? PromotionVoucherId{set;get;}
        public virtual PromotionVoucher? PromotionVoucher{set;get;}
        public int? PromotionVoucherName{set;get;}
        public int? PromotionCouponId{set;get;}
        public virtual PromotionCoupon? PromotionCoupon{set;get;}
        public int? PromotionCouponName{set;get;}
        public DateTime AppliedAt{set;get;}
        public List<OrderPromotionReward>? OrderPromotionReward{set;get;} = new List<OrderPromotionReward>();
    }
}