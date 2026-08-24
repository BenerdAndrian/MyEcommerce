using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ef;

namespace es
{
    [Table("OrderPromotions")]
    public class OrderPromotion
    {
        [Key]
        public int OrderPromotionId { set; get; }
        public int OrderId{set;get;}
        public virtual Order Order{set;get;} = null!;
        public int PromotionId{set;get;}
        public virtual Promotion Promotion{set;get;}=null!;
        public int? PromotionVoucherId{set;get;}
        public virtual PromotionVoucher? PromotionVoucher{set;get;}
        public string? VoucherName{set;get;} = null!;
        public string? VoucherCode{set;get;} = null!;
        public int? PromotionCouponId{set;get;}
        public virtual PromotionCoupon? PromotionCoupon{set;get;}
        public string? CouponName{set;get;} = null!;
        public string? CouponCode{set;get;} = null!;
        public DateTime AppliedAt{set;get;}
        public ICollection<OrderPromotionReward> OrderPromotionRewards = new List<OrderPromotionReward>();
    }
}